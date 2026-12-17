using Microsoft.EntityFrameworkCore;
using SGCP.Api.Comun;
using SGCP.Api.Contratos.Peticiones;
using SGCP.Api.Contratos.Respuestas;
using SGCP.Api.Datos;
using SGCP.Api.Dominio.Enumeraciones;
using SGCP.Api.Patrones.Comercial;
namespace SGCP.Api.Servicios;

public record PedidoConfirmado(Guid Id, string Codigo, List<LineaReservada> Lineas);

public class ServicioConfirmarPedido(SgcpContext db,
        UnidadTrabajo unidad,
        ServicioCotizaciones cotizaciones,
        ServicioPrecios precios,
        GeneradorCodigo codigos,
        ServicioAuditoria auditoria,
        ServicioEliminacion eliminacion,
        ServicioInventario inventario)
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
        auditoria.Registrar("CONFIRMAR", "Pedido", pedido.Id);
        await db.SaveChangesAsync();
        var lineas = await inventario.ReservarPedido(pedido.Id);
        return new PedidoConfirmado(pedido.Id, pedido.Codigo, lineas);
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
