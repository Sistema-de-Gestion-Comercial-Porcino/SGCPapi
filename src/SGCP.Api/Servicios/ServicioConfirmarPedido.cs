using Microsoft.EntityFrameworkCore;
using SGCP.Api.Comun;
using SGCP.Api.Contratos.Peticiones;
using SGCP.Api.Contratos.Respuestas;
using SGCP.Api.Datos;
using SGCP.Api.Dominio.Enumeraciones;
using SGCP.Api.Patrones.Comercial;
namespace SGCP.Api.Servicios;

/// <summary>Sprint 6 · <paramref name="Descuento"/>: el único descuento que quedó (el mayor entre fidelización, ofertas y cupón).
/// <paramref name="CondicionRegistrada"/>: al contado, la condición de pago ya quedó acordada (no hace falta registrarla aparte).</summary>
public record PedidoConfirmado(Guid Id, string Codigo, List<LineaReservada> Lineas, decimal DescuentoFidelidad, DescuentoPedido? Descuento = null,
    bool CondicionRegistrada = false);
public record AjusteRealizado(Guid Id, string Codigo, int LineasAjustadas, decimal TotalProductos);

public class ServicioConfirmarPedido(SgcpContext db,
        UnidadTrabajo unidad,
        ServicioCotizaciones cotizaciones,
        ServicioPrecios precios,
        GeneradorCodigo codigos,
        ServicioAuditoria auditoria,
        ServicioEliminacion eliminacion,
        ServicioInventario inventario,
        ServicioFidelidad fidelidad,
        ServicioPromociones promociones,
        SGCP.Api.Seguridad.ActorActual actor)
{
    public async Task<Guid> ConfirmarAsync(PedidoPeticion p) => (await Confirmar(p)).Id;

    /// <summary>Confirma el pedido y, en la misma operación, reserva solo el stock físico que haya (Sprint 6). Devuelve qué se
    /// reservó y qué falta producir de cada línea.</summary>
    public Task<PedidoConfirmado> Confirmar(PedidoPeticion p) => unidad.Ejecutar(async () =>
    {
        var c = await cotizaciones.Obtener(p.CotizacionId);
        Validar.NoEliminado(c, $"La cotización {c.Codigo}", "cotizacionId");
        await cotizaciones.VerificarVersion(c.Id);
        if (c.Pedido is not null)
            throw new ReglaException("COTIZACION_YA_TIENE_PEDIDO", "La cotización ya generó un pedido.").ConDetalle("CotizacionId", p.CotizacionId, "Cotización " + c.Codigo);
        if (c.Estado != EstadoCotizacion.ACEPTADA)
            throw new ReglaException("COTIZACION_NO_ACEPTADA", "Solo una cotización aceptada permite confirmar.").ConDetalle("CotizacionId", p.CotizacionId, "Cotización " + c.Codigo);
        if (c.VigenteHasta is null || c.VigenteHasta <= DateTime.UtcNow)
            throw new ReglaException("COTIZACION_NO_VIGENTE", "La aceptación ya no está vigente; renueva el acuerdo.").ConDetalle("VigenteHasta", null, "Cotización " + c.Codigo);
        if (!c.Cliente.Activo)
            throw new ReglaException("CLIENTE_NO_ACTIVO", "El cliente está desactivado.").ConDetalle("ClienteId", null, "Cotización " + c.Codigo);
        // Sprint 6 · el comprador puede cancelar su cotización mientras no sea pedido: se reescribe el estado (es token de
        // concurrencia) para que una cancelación simultánea haga fallar esta confirmación en lugar de dejar las dos.
        db.Entry(c).Property(x => x.Estado).IsModified = true;
        var builder = new PedidoBuilder()
            .ParaCliente(c.Cliente)
            .DesdeCotizacion(c)
            .ConCodigo(await codigos.SiguienteAsync("PED"))
            .ConFechaComprometida(Consultas.Utc(p.FechaComprometida))
            .ConCondicionPago(p.CondicionPago);
        foreach (var d in c.Detalles)
        {
            if (!d.Producto.Activo)
                throw new ReglaException("PRODUCTO_NO_ACTIVO", "La cotización contiene un producto desactivado.").ConDetalle("ProductoId", null, "Cotización " + c.Codigo);
            var precio = await precios.Vigente(d.ProductoId) ?? throw new ReglaException("SIN_COSTO_VIGENTE",
                    "El producto no tiene costo vigente.",
                    409,
                    d.Producto.Nombre).ConDetalle("CotizacionId", p.CotizacionId, "Cotización " + c.Codigo);
            builder.AgregarDetalle(d.ProductoId, d.Cantidad, d.Unidad, d.PrecioUnitario, precio.CostoReferencia);
        }
        var pedido = builder.Construir();
        // El código de seguimiento es al azar: que se repita es prácticamente imposible, pero se comprueba igual.
        while (await db.Pedidos.AnyAsync(x => x.CodigoSeguimiento == pedido.CodigoSeguimiento))
            pedido.CodigoSeguimiento = CodigoSeguimiento.Nuevo();
        db.Pedidos.Add(pedido);
        decimal acumulado = 0;
        foreach (var detalle in pedido.Detalles.OrderBy(x => x.Id))
        {
            var previo = Consultas.Dinero(acumulado);
            acumulado += detalle.CantidadConfirmada * detalle.PrecioAcordado;
            db.Cargos.Add(new SGCP.Api.Dominio.Entidades.Cargo
            {
                PedidoId = pedido.Id,
                DetallePedidoId = detalle.Id,
                Tipo = TipoCargo.PRODUCTO,
                // M-06: el nombre del producto distingue un cargo de otro al aplicar señas y pagos.
                Concepto = c.Detalles.First(d => d.ProductoId == detalle.ProductoId).Producto.Nombre + " · pedido " + pedido.Codigo,
                Importe = Consultas.Dinero(acumulado) - previo,
                Fecha = DateTime.UtcNow
            });
        }
        // Sprint 6 · El contado elegido al confirmar es la condición acordada: sin ella Cobranza mostraba el pedido «sin
        // condición» y no se podía despachar aunque estuviera pagado. El crédito sigue pidiendo importe, vencimiento y garantía.
        var alContado = pedido.CondicionPago == FormaPago.CONTADO;
        if (alContado)
            db.CondicionesPago.Add(new SGCP.Api.Dominio.Entidades.CondicionPago
            {
                PedidoId = pedido.Id, Modalidad = FormaPago.CONTADO, ImporteAutorizado = 0, FechaAcuerdo = DateTime.UtcNow,
                ResponsableId = actor.Id, Activa = true
            });
        auditoria.Registrar("CONFIRMAR", "Pedido", pedido.Id);
        await db.SaveChangesAsync();
        var lineas = await inventario.ReservarPedido(pedido.Id);
        var descuento = await promociones.Aplicar(pedido, c.Cupon);
        return new PedidoConfirmado(pedido.Id, pedido.Codigo, lineas, pedido.DescuentoFidelidad, descuento, alContado);
    });
    /// <summary>Sprint 6 · Ajuste de un pedido confirmado, acordado con el cliente y antes de prepararlo: cada línea baja a su
    /// nueva cantidad o sale del pedido (0). Se liberan y se vuelven a reservar sus kilos, y el cargo pasa a lo que se entrega.
    /// No baja un cargo por debajo de lo ya pagado.</summary>
    public Task<AjusteRealizado> Ajustar(Guid id, AjustePedidoPeticion p) => unidad.Ejecutar(async () =>
    {
        Validar.Motivo(p.Motivo);
        var motivo = p.Motivo.Trim();
        var pedido = await db.Pedidos.Include(x => x.Detalles).ThenInclude(x => x.Producto).SingleOrDefaultAsync(x => x.Id == id)
            ?? throw new ReglaException("NO_ENCONTRADO", "Pedido no encontrado.", 404).ConDetalle("PedidoId", null, "Pedido seleccionado");
        if (pedido.EstadoComercial != EstadoComercial.CONFIRMADO)
            throw new ReglaException("PEDIDO_NO_VIGENTE", "Solo se ajusta un pedido confirmado.").ConDetalle("PedidoId", null, "Pedido " + pedido.Codigo);
        if (await db.Entregas.AnyAsync(e => e.PedidoId == id && e.Estado != EstadoEntrega.CANCELADA))
            throw new ReglaException("ENTREGA_EN_CURSO", "El pedido ya tiene una entrega. Elimina la entrega preparada para ajustarlo; si ya salió, registra una resolución comercial.")
                .ConDetalle("PedidoId", null, "Pedido " + pedido.Codigo);
        if (p.Lineas.Select(x => x.DetallePedidoId).Distinct().Count() != p.Lineas.Count)
            throw ReglaException.EnCampo("AJUSTE_INVALIDO", "Cada línea va una sola vez en el ajuste.", "Lineas");
        var cambios = new List<(SGCP.Api.Dominio.Entidades.DetallePedido Detalle, decimal Cantidad)>();
        for (var i = 0; i < p.Lineas.Count; i++)
        {
            var l = p.Lineas[i];
            var detalle = pedido.Detalles.SingleOrDefault(x => x.Id == l.DetallePedidoId)
                ?? throw ReglaException.EnCampo("AJUSTE_INVALIDO", "La línea no es de este pedido.", $"Lineas[{i}].DetallePedidoId", l.DetallePedidoId);
            if (detalle.Estado == EstadoDetalle.CANCELADO)
                throw ReglaException.EnCampo("AJUSTE_INVALIDO", $"{detalle.Producto.Nombre} ya salió del pedido.", $"Lineas[{i}].Cantidad", l.Cantidad);
            if (l.Cantidad < 0 || l.Cantidad > detalle.CantidadAcordada || decimal.Round(l.Cantidad, 3) != l.Cantidad
                || (detalle.Unidad == "unidad" && decimal.Truncate(l.Cantidad) != l.Cantidad))
                throw ReglaException.EnCampo("AJUSTE_INVALIDO",
                    $"{detalle.Producto.Nombre}: el ajuste solo reduce. Indica entre 0 y {detalle.CantidadAcordada:0.###} {detalle.Unidad}" +
                    (detalle.Unidad == "unidad" ? ", en unidades enteras." : "; para agregar, cotiza de nuevo."), $"Lineas[{i}].Cantidad", l.Cantidad);
            if (l.Cantidad != detalle.CantidadAcordada)
                cambios.Add((detalle, l.Cantidad));
        }
        if (cambios.Count == 0)
            throw ReglaException.EnCampo("AJUSTE_SIN_CAMBIOS", "Ninguna cantidad cambia.", "Lineas");
        var quedan = pedido.Detalles.Where(x => x.Estado != EstadoDetalle.CANCELADO)
            .Count(x => (cambios.Any(c => c.Detalle.Id == x.Id) ? cambios.Single(c => c.Detalle.Id == x.Id).Cantidad : x.CantidadAcordada) > 0);
        if (quedan == 0)
            throw ReglaException.EnCampo("AJUSTE_VACIO", "El ajuste quitaría todo el pedido: para eso, cancélalo con su motivo.", "Lineas");
        foreach (var (detalle, cantidad) in cambios)
        {
            var cargo = await db.Cargos.SingleOrDefaultAsync(x => x.DetallePedidoId == detalle.Id && !x.Anulado && x.Tipo == TipoCargo.PRODUCTO);
            if (cargo is not null)
            {
                var aplicado = (await (from a in db.AplicacionesPago
                                       join pago in db.Pagos on a.PagoId equals pago.Id
                                       where a.CargoId == cargo.Id && !pago.Anulado
                                       select a.Importe).ToListAsync()).Sum();
                var nuevo = Consultas.Dinero(cantidad * detalle.PrecioAcordado);
                if (aplicado > nuevo)
                    throw ReglaException.EnCampo("PAGO_MAYOR_AL_AJUSTE",
                        $"{detalle.Producto.Nombre} ya tiene pagos por Bs {aplicado:0.00}; con {cantidad:0.###} {detalle.Unidad} quedaría en Bs {nuevo:0.00}. Anula ese pago antes de ajustar.",
                        "Lineas", cantidad, 409);
            }
            var anterior = detalle.CantidadAcordada;
            await inventario.AjustarLinea(detalle, cantidad, motivo);
            if (cargo is not null)
            {
                if (cantidad == 0)
                {
                    cargo.Anulado = true;
                    cargo.MotivoAnulacion = "Línea quitada del pedido: " + motivo;
                }
                else
                    cargo.Importe = Consultas.Dinero(detalle.CantidadConfirmada * detalle.PrecioAcordado);
            }
            auditoria.Registrar($"AJUSTAR_LINEA {anterior:0.###} -> {cantidad:0.###} {detalle.Unidad}: {motivo}", "DetallePedido", detalle.Id);
        }
        pedido.CostoEstimadoConfirmado = Consultas.Dinero(pedido.Detalles.Sum(d => d.CantidadConfirmada * d.CostoReferenciaAcordado));
        pedido.MargenEstimadoConfirmado = Consultas.Dinero(pedido.Detalles.Sum(d => d.CantidadConfirmada * (d.PrecioAcordado - d.CostoReferenciaAcordado)));
        auditoria.Registrar("AJUSTAR_PEDIDO: " + motivo, "Pedido", pedido.Id);
        await db.SaveChangesAsync();
        await fidelidad.Recalcular(pedido.Id);
        await promociones.Recalcular(pedido.Id);
        return new AjusteRealizado(pedido.Id, pedido.Codigo, cambios.Count,
            Consultas.Dinero(pedido.Detalles.Sum(d => d.CantidadConfirmada * d.PrecioAcordado)));
    });

    /// <summary>Sprint 6 · «Entregar solo lo reservado»: con acuerdo del cliente, cada línea incompleta baja a lo que ya está
    /// reservado (las que no tienen nada salen del pedido), para preparar y entregar lo que hay sin esperar la producción.</summary>
    public Task<AjusteRealizado> EntregarLoReservado(Guid id, string motivo) => unidad.Ejecutar(async () =>
    {
        var pedido = await db.Pedidos.Include(x => x.Detalles).SingleOrDefaultAsync(x => x.Id == id)
            ?? throw new ReglaException("NO_ENCONTRADO", "Pedido no encontrado.", 404).ConDetalle("PedidoId", null, "Pedido seleccionado");
        var ids = pedido.Detalles.Select(x => x.Id).ToArray();
        var reservas = await db.Reservas.Where(r => ids.Contains(r.DetallePedidoId) && r.Estado == EstadoReserva.ACTIVA)
            .Select(r => new { r.DetallePedidoId, r.Cantidad }).ToListAsync();
        var lineas = pedido.Detalles.Where(d => d.Estado != EstadoDetalle.CANCELADO)
            .Select(d => new { d, Reservado = reservas.Where(r => r.DetallePedidoId == d.Id).Sum(r => r.Cantidad) })
            .Where(x => x.Reservado < x.d.CantidadConfirmada)
            .Select(x => new AjusteLineaPeticion(x.d.Id, Math.Min(x.Reservado, x.d.CantidadAcordada))).ToList();
        if (lineas.Count == 0)
            throw ReglaException.EnCampo("AJUSTE_SIN_CAMBIOS", "Todo el pedido ya está reservado: se puede preparar tal cual.", "Motivo");
        return await Ajustar(id, new AjustePedidoPeticion(lineas, motivo));
    });

    public Task<bool> Cancelar(Guid id, string motivo) => unidad.Ejecutar(async () =>
    {
        var x = await db.Pedidos.Include(x => x.Detalles)
            .SingleOrDefaultAsync(x => x.Id == id) ?? throw new ReglaException("NO_ENCONTRADO", "Pedido no encontrado.", 404).ConDetalle("PedidoId", null, "Pedido seleccionado");
        if (x.EstadoComercial != EstadoComercial.CONFIRMADO)
            throw new ReglaException("TRANSICION_INVALIDA", "Solo puedes cancelar un pedido confirmado.").ConDetalle("Id", null, "Pedido " + x.Codigo);
        if (await db.Senas.AnyAsync(s => s.PedidoId == id && s.ResueltaEn == null))
            throw new ReglaException("SENA_SIN_ACUERDO", "Registra el acuerdo de resolución de las señas antes de cancelar; no hay devolución ni retención automáticas.").ConDetalle("Motivo", null, "Pedido " + x.Codigo);
        var detalleIds = x.Detalles.Select(d => d.Id).ToArray();
        var reservas = await db.Reservas.Where(r => detalleIds.Contains(r.DetallePedidoId) && r.Estado != EstadoReserva.LIBERADA).ToListAsync();
        if (reservas.Any(r => r.Estado == EstadoReserva.CONSUMIDA))
            throw new ReglaException("PEDIDO_DESPACHADO", "El pedido ya fue despachado; requiere resolución comercial.").ConDetalle("Motivo", null, "Pedido " + x.Codigo);
        foreach (var reserva in reservas)
        {
            reserva.Estado = EstadoReserva.LIBERADA;
            reserva.MotivoLiberacion = motivo.Trim();
        }
        var entrega = await db.Entregas.SingleOrDefaultAsync(e => e.PedidoId == id);
        if (entrega is not null)
        {
            if (entrega.Estado != EstadoEntrega.PREPARADA && entrega.Estado != EstadoEntrega.CANCELADA)
                throw new ReglaException("PEDIDO_DESPACHADO", "La entrega ya salió; requiere resolución comercial.").ConDetalle("Motivo", null, "Pedido " + x.Codigo);
            entrega.Estado = EstadoEntrega.CANCELADA;
            entrega.Version++;
            entrega.ObservacionRecepcion = motivo.Trim();
        }
        // H-02: un pedido cancelado antes del despacho deja de cobrarse. Sus cargos (producto y servicio) quedan anulados
        // con el motivo; el historial se conserva. Las señas ya exigen su acuerdo arriba; un pago aplicado exige anularlo antes.
        var cargos = await db.Cargos.Where(c => c.PedidoId == id && !c.Anulado).ToListAsync();
        var cargoIds = cargos.Select(c => c.Id).ToArray();
        if (await db.AplicacionesPago.AnyAsync(a => cargoIds.Contains(a.CargoId) && a.SenaId == null && db.Pagos.Any(p => p.Id == a.PagoId && !p.Anulado)))
            throw new ReglaException("PEDIDO_CON_PAGOS", "El pedido tiene pagos aplicados a sus cargos; anula esos pagos antes de cancelar.").ConDetalle("Motivo", null, "Pedido " + x.Codigo);
        foreach (var cargo in cargos)
        {
            cargo.Anulado = true;
            cargo.MotivoAnulacion = "Pedido cancelado: " + motivo.Trim();
        }
        x.EstadoComercial = EstadoComercial.CANCELADO;
        x.MotivoCancelacion = motivo.Trim();
        foreach (var d in x.Detalles)
            d.Estado = EstadoDetalle.CANCELADO;
        auditoria.Registrar("CANCELAR: " + motivo.Trim(), "Pedido", id);
        return true;
    });

    /// <summary>
    /// Pedido: nunca se borra de la base, porque sus cargos, pagos, reservas y entrega lo nombran. Uno CANCELADO o CERRADO
    /// va a la papelera; uno abierto no se elimina: PEDIDO_ABIERTO (cancelarlo primero, con su motivo).
    /// </summary>
    public Task<EliminacionRespuesta> Eliminar(Guid id, string? motivo) => unidad.Ejecutar(async () =>
    {
        var pedido = await db.Pedidos.FindAsync(id) ?? throw new ReglaException("NO_ENCONTRADO", "Pedido no encontrado.", 404);
        if (pedido.EstadoComercial is not (EstadoComercial.CANCELADO or EstadoComercial.CERRADO))
            throw new ReglaException("PEDIDO_ABIERTO",
                $"El pedido {pedido.Codigo} sigue abierto. Cancélalo primero con su motivo (o espera a que se cierre) para eliminarlo.",
                409, new { campo = "id", valor = pedido.Codigo, motivo = "Abierto" });
        var vinculos = ServicioEliminacion.Vinculos(
            (true, "cotización"),
            (await db.Cargos.AnyAsync(x => x.PedidoId == id), "cargos"),
            (await db.Entregas.AnyAsync(x => x.PedidoId == id), "entrega"));
        return eliminacion.Eliminar(pedido, "Pedido", id, motivo, vinculos);
    });
}
