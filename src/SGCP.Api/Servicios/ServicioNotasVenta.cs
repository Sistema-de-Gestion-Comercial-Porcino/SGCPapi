using Microsoft.EntityFrameworkCore;
using SGCP.Api.Comun;
using SGCP.Api.Datos;
using SGCP.Api.Dominio.Entidades;
using SGCP.Api.Dominio.Enumeraciones;
using SGCP.Api.Seguridad;

namespace SGCP.Api.Servicios;

/// <summary>Emisión de la nota de venta. Sprint 6 (observación de la defensa: «¿dónde está la automatización?»): la nota se
/// emite sola cuando la entrega queda ENTREGADA (recepción conforme o resolución comercial); la emisión manual sigue para
/// volver a emitir una nota anulada.</summary>
public class ServicioNotasVenta(SgcpContext db, UnidadTrabajo unidad, ActorActual actor)
{
    public Task<Guid> Emitir(Guid pedidoId) => unidad.Ejecutar(async () => (await Crear(pedidoId, lanzar: true, automatica: false))!.Value);

    /// <summary>Emite la nota al entregar el pedido. No falla la entrega: si el pedido ya tiene nota o no suma importe, no hace nada.</summary>
    public async Task<Guid?> EmitirAutomatica(Guid pedidoId)
    {
        await db.SaveChangesAsync();
        return await Crear(pedidoId, lanzar: false, automatica: true);
    }

    private async Task<Guid?> Crear(Guid pedidoId, bool lanzar, bool automatica)
    {
        Guid? Fallar(string codigo, string mensaje, int estado = 409) => lanzar ? throw new ReglaException(codigo, mensaje, estado) : null;
        var pedido = await db.Pedidos.AsNoTracking().Vigentes().Include(x => x.Cliente).SingleOrDefaultAsync(x => x.Id == pedidoId);
        if (pedido is null)
            return Fallar("NO_ENCONTRADO", "Pedido no encontrado.", 404);
        if (pedido.EstadoComercial == EstadoComercial.CANCELADO)
            return Fallar("PEDIDO_NO_VIGENTE", "El pedido está cancelado.");
        var entrega = await db.Entregas.AsNoTracking().Vigentes()
            .Where(x => x.PedidoId == pedidoId).OrderByDescending(x => x.FechaReal).FirstOrDefaultAsync();
        if (entrega?.Estado != EstadoEntrega.ENTREGADA)
            return Fallar("PEDIDO_NO_ENTREGADO", "La nota de venta se emite al entregar el pedido.");
        if (await db.NotasVenta.AnyAsync(x => x.PedidoId == pedidoId && !x.Anulada))
            return Fallar("NOTA_YA_EMITIDA", "El pedido ya tiene una nota de venta vigente.");

        var cargos = await db.Cargos.AsNoTracking().Vigentes()
            .Where(x => x.PedidoId == pedidoId && !x.Anulado)
            .OrderBy(x => x.Tipo == TipoCargo.PRODUCTO ? 0 : x.Tipo == TipoCargo.SERVICIO ? 1 : 2)
            .ThenBy(x => x.Fecha).ThenBy(x => x.Id).ToListAsync();
        var detalles = await db.DetallesPedido.AsNoTracking().Include(x => x.Producto).Where(x => x.PedidoId == pedidoId).ToDictionaryAsync(x => x.Id);
        var lineas = new List<NotaVentaLinea>();
        foreach (var cargo in cargos)
        {
            var cantidad = 1m;
            var unidadMedida = "servicio";
            var concepto = cargo.Concepto;
            var precio = cargo.Importe;
            if (cargo.Tipo == TipoCargo.PRODUCTO && cargo.DetallePedidoId is Guid detalleId && detalles.TryGetValue(detalleId, out var detalle))
            {
                cantidad = detalle.CantidadConfirmada;
                unidadMedida = detalle.Unidad;
                concepto = detalle.Producto.Nombre;
                precio = detalle.PrecioAcordado;
            }
            if (cargo.Tipo == TipoCargo.AJUSTE)
            {
                cantidad = 1m;
                unidadMedida = "ajuste";
                precio = cargo.Importe;
            }
            lineas.Add(new NotaVentaLinea { Orden = lineas.Count + 1, Cantidad = cantidad, Unidad = unidadMedida, Concepto = concepto, PrecioUnitario = precio, Subtotal = cargo.Importe });
        }
        var total = lineas.Sum(x => x.Subtotal);
        if (total <= 0)
            return Fallar("NOTA_SIN_IMPORTE", "La suma de los cargos vigentes debe ser mayor que cero.");
        // Cómo quedó la venta al entregar: al contado (ya pagada) o al crédito (a cuenta, saldo y vencimiento).
        var pagado = await Pagado(db, pedidoId);
        var condicion = await db.CondicionesPago.AsNoTracking().Where(x => x.PedidoId == pedidoId && x.Activa)
            .Select(x => new { x.Modalidad, x.Vencimiento }).FirstOrDefaultAsync();
        var credito = condicion?.Modalidad == FormaPago.CREDITO_ACORDADO;
        var numero = (await db.NotasVenta.Select(x => (int?)x.Numero).MaxAsync() ?? 0) + 1;
        var nota = new NotaVenta
        {
            Numero = numero,
            Codigo = $"NV-{numero:000000}",
            PedidoId = pedido.Id,
            ClienteId = pedido.ClienteId,
            NombreCliente = pedido.Cliente.Nombre,
            DocumentoCliente = pedido.Cliente.IdentificacionFiscal,
            DireccionCliente = pedido.Cliente.Direccion,
            Fecha = DateTime.UtcNow,
            Total = total,
            Condicion = credito ? nameof(FormaPago.CREDITO_ACORDADO) : nameof(FormaPago.CONTADO),
            Vencimiento = credito ? condicion!.Vencimiento : null,
            PagadoAlEmitir = Math.Min(pagado, total),
            SaldoAlEmitir = Math.Max(0, total - pagado),
            EmitidaPorId = actor.Id,
            Lineas = lineas
        };
        db.NotasVenta.Add(nota);
        db.RegistrosAuditoria.Add(new RegistroAuditoria
        {
            Operacion = (automatica ? "EMITIR_NOTA_VENTA_AUTOMATICA al entregar el pedido " + pedido.Codigo : "EMITIR_NOTA_VENTA")
                + (credito ? $" · al crédito, saldo Bs {total - pagado:0.00}" : " · al contado"),
            Entidad = "NotaVenta", EntidadId = nota.Id, Fecha = DateTime.UtcNow, UsuarioId = actor.Id
        });
        await db.SaveChangesAsync();
        return nota.Id;
    }

    /// <summary>Lo pagado (pagos no anulados) a los cargos del pedido.</summary>
    public static Task<decimal> Pagado(SgcpContext db, Guid pedidoId) =>
        (from a in db.AplicacionesPago join p in db.Pagos on a.PagoId equals p.Id
         join c in db.Cargos on a.CargoId equals c.Id
         where c.PedidoId == pedidoId && !p.Anulado && p.EliminadoEn == null
         select a.Importe).SumAsync();
}
