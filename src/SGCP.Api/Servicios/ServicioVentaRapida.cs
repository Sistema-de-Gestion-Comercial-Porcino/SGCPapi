using Microsoft.EntityFrameworkCore;
using SGCP.Api.Comun;
using SGCP.Api.Contratos.Peticiones;
using SGCP.Api.Datos;
using SGCP.Api.Dominio.Enumeraciones;
using SGCP.Api.Seguridad;

namespace SGCP.Api.Servicios;

public record VentaRapidaRealizada(Guid PedidoId, string Pedido, Guid CotizacionId, decimal Total, decimal DescuentoFidelidad,
    decimal Pagado, decimal Saldo, FormaPago Modalidad, bool Completo, List<LineaReservada> Lineas, string? Recibo = null,
    Guid? NotaVentaId = null, string? NotaVenta = null, Guid? ClienteId = null, string? CodigoSeguimiento = null, DescuentoPedido? Descuento = null);

/// <summary>Sprint 6 · Venta directa (observación de la defensa: «flujo simple, registrar rápido»): el personal toma la venta
/// de quien llega al local o llama, aunque sea su primera compra (se registra al cliente en la misma operación). En una sola operación:
/// arma la cotización con el precio vigente, la presenta y la acepta, confirma el pedido (que reserva solo el stock que hay),
/// registra la garantía, el pago inicial y la condición de pago. Si algo falla, no queda nada a medias.</summary>
public class ServicioVentaRapida(SgcpContext db, UnidadTrabajo unidad, ActorActual actor, ServicioAuditoria auditoria,
    ServicioCotizaciones cotizaciones, ServicioPrecios precios, ServicioConfirmarPedido confirmar, ServicioFinanzas finanzas,
    ServicioEntregas entregas, ServicioClientes clientes)
{
    public Task<VentaRapidaRealizada> Vender(VentaRapidaPeticion p) => unidad.Ejecutar(async () =>
    {
        if (p.Lineas.Select(x => x.ProductoId).Distinct().Count() != p.Lineas.Count)
            throw ReglaException.EnCampo("VENTA_INVALIDA", "Cada producto va una sola vez; suma las cantidades en una línea.", "Lineas", null);
        if (p.Modalidad == FormaPago.CREDITO_ACORDADO || p.Pago is not null)
            if (!actor.Tiene("pagos.administrar"))
                throw new ReglaException("SIN_PERMISO", "Tu perfil no registra pagos ni créditos; vende al contado sin pago o pide a Finanzas.", 403);
        if (p.Modalidad == FormaPago.CONTADO && (p.Vencimiento is not null || p.Garantia is not null))
            throw ReglaException.EnCampo("VENTA_INVALIDA", "La venta al contado no lleva vencimiento ni garantía.", "Modalidad", p.Modalidad);
        if (p.ClienteId is not null && p.ClienteNuevo is not null)
            throw ReglaException.EnCampo("VENTA_INVALIDA", "Elige un cliente registrado o registra uno nuevo, no los dos.", "ClienteNuevo", null);
        var clienteId = p.ClienteId ?? await RegistrarCliente(p.ClienteNuevo);

        var detalles = new List<DetalleCotizacionPeticion>();
        foreach (var l in p.Lineas)
        {
            var producto = await db.Productos.AsNoTracking().SingleOrDefaultAsync(x => x.Id == l.ProductoId && x.Activo)
                ?? throw ReglaException.EnCampo("PRODUCTO_NO_ACTIVO", "Uno de los productos no está habilitado.", "Lineas", l.ProductoId, 409);
            Validar.Cantidad(l.Cantidad, "Lineas");
            var precio = await precios.Vigente(l.ProductoId)
                ?? throw ReglaException.EnCampo("SIN_PRECIO_VIGENTE", $"{producto.Nombre} no tiene precio vigente.", "Lineas", l.ProductoId, 409);
            detalles.Add(new DetalleCotizacionPeticion(l.ProductoId, l.Cantidad, producto.UnidadVenta, precio.PrecioVenta));
        }
        var cotizacion = await cotizaciones.Guardar(null, new CotizacionPeticion(clienteId, p.Canal, DateTime.UtcNow.AddDays(1), detalles, p.Cupon ?? ""));
        await cotizaciones.Cambiar(cotizacion, EstadoCotizacion.PRESENTADA);
        await cotizaciones.Cambiar(cotizacion, EstadoCotizacion.ACEPTADA, "Venta directa");
        // En mostrador se entrega ya: la fecha comprometida es este momento (el pedido exige una fecha futura, de ahí el minuto).
        var entrega = p.SeLlevaAhora ? DateTime.UtcNow.AddMinutes(1)
            : p.FechaEntrega is null ? DateTime.UtcNow.AddHours(2) : Consultas.Utc(p.FechaEntrega.Value);
        var pedido = await confirmar.Confirmar(new PedidoPeticion(cotizacion, entrega, p.Modalidad));
        await db.SaveChangesAsync();

        var pagado = 0m;
        string? recibo = null;
        if (p.Pago is not null)
        {
            var deuda = (await finanzas.Saldos(pedidoId: pedido.Id)).Sum(x => x.Saldo);
            var importe = p.Pago.Todo ? deuda : p.Pago.Importe;
            Validar.Dinero(importe);
            if (importe > deuda)
                throw ReglaException.EnCampo("PAGO_MAYOR_AL_SALDO", $"El pedido suma Bs {deuda:0.00}; el pago no puede ser mayor.", "Pago.Importe", p.Pago.Importe);
            recibo = (await finanzas.Pago(new PagoPeticion(clienteId, importe, DateTime.UtcNow, p.Pago.Medio,
                Comprobante: p.Pago.Comprobante, PedidoId: pedido.Id))).Referencia;
            pagado = importe;
        }
        if (p.Garantia is not null)
            await finanzas.RegistrarGarantia(pedido.Id, p.Garantia);
        var saldo = (await finanzas.Saldos(pedidoId: pedido.Id)).Sum(x => x.Saldo);
        // Crédito solo por lo que queda después del pago inicial; si ya pagó todo, queda al contado.
        var modalidad = p.Modalidad == FormaPago.CREDITO_ACORDADO && saldo > 0 ? FormaPago.CREDITO_ACORDADO : FormaPago.CONTADO;
        if (modalidad == FormaPago.CREDITO_ACORDADO)
            await finanzas.Condicion(pedido.Id, new CondicionPeticion(FormaPago.CREDITO_ACORDADO, saldo,
                p.Vencimiento is null ? null : Consultas.Utc(p.Vencimiento.Value)));
        else if (!pedido.CondicionRegistrada)
            // Se pidió crédito pero pagó todo: queda al contado (si se pidió contado, ya lo registró la confirmación).
            await finanzas.Condicion(pedido.Id, new CondicionPeticion(FormaPago.CONTADO, 0, null));
        // Venta en mostrador: si el cliente se lleva el producto ahora, se entrega en el acto y la nota de venta sale ya.
        Guid? notaId = null;
        string? nota = null;
        if (p.SeLlevaAhora)
        {
            var faltan = pedido.Lineas.Where(x => x.Falta > 0).Select(x => $"{x.Producto} {x.Falta:0.###} {x.Unidad}").ToList();
            if (faltan.Count > 0)
                throw ReglaException.EnCampo("FALTA_STOCK", "No hay en cámara todo lo que se lleva: falta " + string.Join(", ", faltan)
                    + ". Quita esa cantidad o desmarca «Se lo lleva ahora» para que quede por producir.", "SeLlevaAhora", true, 409);
            if (modalidad == FormaPago.CONTADO && saldo > 0)
                throw ReglaException.EnCampo("PAGO_PENDIENTE", $"Al contado, para llevárselo ahora debe pagar todo (Bs {saldo + pagado:0.00}). "
                    + "Registra el pago completo o véndelo al crédito.", "Pago.Importe", pagado, 409);
            notaId = await entregas.EntregarEnMostrador(pedido.Id);
            if (notaId is Guid id)
                nota = await db.NotasVenta.Where(x => x.Id == id).Select(x => x.Codigo).SingleAsync();
        }
        var ficha = await db.Pedidos.AsNoTracking().SingleAsync(x => x.Id == pedido.Id);
        var total = (await db.Cargos.AsNoTracking().Vigentes().Where(x => x.PedidoId == pedido.Id && !x.Anulado).Select(x => x.Importe).ToListAsync()).Sum();
        auditoria.Registrar($"VENTA_DIRECTA {modalidad}" + (p.ClienteNuevo is null ? "" : " · cliente nuevo") + $" · pagado Bs {pagado:0.00}" + (p.SeLlevaAhora ? " · entregada en mostrador" : ""), "Pedido", pedido.Id);
        return new VentaRapidaRealizada(pedido.Id, pedido.Codigo, cotizacion, total, ficha.DescuentoFidelidad, pagado, saldo, modalidad,
            pedido.Lineas.All(x => x.Falta == 0), pedido.Lineas, recibo, notaId, nota, clienteId, ficha.CodigoSeguimiento, pedido.Descuento);
    });

    /// <summary>Cliente que compra por primera vez: se registra con lo mínimo (nombre, teléfono y tipo). Si su teléfono ya está
    /// en una ficha activa, se avisa para no duplicarlo.</summary>
    private async Task<Guid> RegistrarCliente(ClientePeticion? nuevo)
    {
        if (nuevo is null)
            throw ReglaException.EnCampo("CLIENTE_REQUERIDO", "Elige el cliente o regístralo como cliente nuevo.", "ClienteId", null);
        if (!actor.Tiene("clientes.administrar"))
            throw new ReglaException("SIN_PERMISO", "Tu perfil no registra clientes; pide que lo registren o elige uno de la lista.", 403);
        var digitos = new string(nuevo.Telefono.Where(char.IsDigit).ToArray());
        if (digitos.Length >= 7)
        {
            var final = digitos[^7..];
            var existente = (await db.Clientes.AsNoTracking().Where(x => x.Activo).Select(x => new { x.Nombre, x.Telefono }).ToListAsync())
                .FirstOrDefault(x => new string(x.Telefono.Where(char.IsDigit).ToArray()).EndsWith(final));
            if (existente is not null)
                throw ReglaException.EnCampo("CLIENTE_YA_REGISTRADO", $"Ese teléfono ya es de {existente.Nombre}. Elígelo en «Cliente registrado».",
                    "ClienteNuevo.Telefono", nuevo.Telefono, 409);
        }
        return (await clientes.Guardar(null, nuevo with { Direccion = nuevo.Direccion ?? "", IdentificacionFiscal = nuevo.IdentificacionFiscal ?? "",
            Observaciones = nuevo.Observaciones ?? "" })).Id;
    }
}
