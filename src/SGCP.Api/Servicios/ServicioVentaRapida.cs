using Microsoft.EntityFrameworkCore;
using SGCP.Api.Comun;
using SGCP.Api.Contratos.Peticiones;
using SGCP.Api.Datos;
using SGCP.Api.Dominio.Enumeraciones;
using SGCP.Api.Seguridad;

namespace SGCP.Api.Servicios;

public record VentaRapidaRealizada(Guid PedidoId, string Pedido, Guid CotizacionId, decimal Total, decimal DescuentoFidelidad,
    decimal Pagado, decimal Saldo, FormaPago Modalidad, bool Completo, List<LineaReservada> Lineas);

/// <summary>Sprint 6 · Venta rápida (observación de la defensa: «flujo simple, registrar rápido»). En una sola operación:
/// arma la cotización con el precio vigente, la presenta y la acepta, confirma el pedido (que reserva solo el stock que hay),
/// registra la garantía, el pago inicial y la condición de pago. Si algo falla, no queda nada a medias.</summary>
public class ServicioVentaRapida(SgcpContext db, UnidadTrabajo unidad, ActorActual actor, ServicioAuditoria auditoria,
    ServicioCotizaciones cotizaciones, ServicioPrecios precios, ServicioConfirmarPedido confirmar, ServicioFinanzas finanzas)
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
        var cotizacion = await cotizaciones.Guardar(null, new CotizacionPeticion(p.ClienteId, p.Canal, DateTime.UtcNow.AddDays(1), detalles));
        await cotizaciones.Cambiar(cotizacion, EstadoCotizacion.PRESENTADA);
        await cotizaciones.Cambiar(cotizacion, EstadoCotizacion.ACEPTADA, "Venta rápida");
        var entrega = p.FechaEntrega is null ? DateTime.UtcNow.AddHours(2) : Consultas.Utc(p.FechaEntrega.Value);
        var pedido = await confirmar.Confirmar(new PedidoPeticion(cotizacion, entrega, p.Modalidad));
        await db.SaveChangesAsync();

        var pagado = 0m;
        if (p.Pago is not null)
        {
            Validar.Dinero(p.Pago.Importe);
            var saldos = (await finanzas.Saldos(pedidoId: pedido.Id)).Where(x => x.Saldo > 0).OrderBy(x => x.Tipo).ThenBy(x => x.Concepto).ToList();
            var deuda = saldos.Sum(x => x.Saldo);
            if (p.Pago.Importe > deuda)
                throw ReglaException.EnCampo("PAGO_MAYOR_AL_SALDO", $"El pedido suma Bs {deuda:0.00}; el pago no puede ser mayor.", "Pago.Importe", p.Pago.Importe);
            var aplicaciones = new List<AplicacionPeticion>();
            var resto = p.Pago.Importe;
            foreach (var s in saldos.TakeWhile(_ => resto > 0))
            {
                var parte = Math.Min(s.Saldo, resto);
                aplicaciones.Add(new AplicacionPeticion(s.CargoId, parte));
                resto -= parte;
            }
            var referencia = string.IsNullOrWhiteSpace(p.Pago.Referencia) ? "VR-" + pedido.Codigo : p.Pago.Referencia.Trim();
            await finanzas.Pago(new PagoPeticion(p.ClienteId, referencia, p.Pago.Importe, DateTime.UtcNow, p.Pago.Medio, aplicaciones));
            pagado = p.Pago.Importe;
        }
        if (p.Garantia is not null)
            await finanzas.RegistrarGarantia(pedido.Id, p.Garantia);
        var saldo = (await finanzas.Saldos(pedidoId: pedido.Id)).Sum(x => x.Saldo);
        // Crédito solo por lo que queda después del pago inicial; si ya pagó todo, queda al contado.
        var modalidad = p.Modalidad == FormaPago.CREDITO_ACORDADO && saldo > 0 ? FormaPago.CREDITO_ACORDADO : FormaPago.CONTADO;
        if (modalidad == FormaPago.CREDITO_ACORDADO)
            await finanzas.Condicion(pedido.Id, new CondicionPeticion(FormaPago.CREDITO_ACORDADO, saldo,
                p.Vencimiento is null ? null : Consultas.Utc(p.Vencimiento.Value)));
        else
            await finanzas.Condicion(pedido.Id, new CondicionPeticion(FormaPago.CONTADO, 0, null));
        var ficha = await db.Pedidos.AsNoTracking().SingleAsync(x => x.Id == pedido.Id);
        var total = (await db.Cargos.AsNoTracking().Vigentes().Where(x => x.PedidoId == pedido.Id && !x.Anulado).Select(x => x.Importe).ToListAsync()).Sum();
        auditoria.Registrar($"VENTA_RAPIDA {modalidad} · pagado Bs {pagado:0.00}", "Pedido", pedido.Id);
        return new VentaRapidaRealizada(pedido.Id, pedido.Codigo, cotizacion, total, ficha.DescuentoFidelidad, pagado, saldo, modalidad,
            pedido.Lineas.All(x => x.Falta == 0), pedido.Lineas);
    });
}
