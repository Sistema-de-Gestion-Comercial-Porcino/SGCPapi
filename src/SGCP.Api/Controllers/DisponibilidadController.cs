using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SGCP.Api.Comun;
using SGCP.Api.Contratos.Respuestas;
using SGCP.Api.Datos;
using SGCP.Api.Dominio.Enumeraciones;

namespace SGCP.Api.Controllers;

/// <summary>Sprint 6 · Disponibilidad de stock y lista «Por producir». Lo que se muestra al cotizar y al confirmar para que
/// nadie se entere de que falta un producto recién al reservar.</summary>
[ApiController, Route("api/v1")]
[ProducesResponseType(typeof(ErrorRespuesta), StatusCodes.Status401Unauthorized)]
[ProducesResponseType(typeof(ErrorRespuesta), StatusCodes.Status403Forbidden)]
public class DisponibilidadController(SgcpContext db, SGCP.Api.Servicios.ServicioInventario inventario) : ControllerBase
{
    /// <summary>Por producto activo: stock físico apto, reservado, disponible, lo que falta para pedidos confirmados y lo
    /// previsto en órdenes de producción abiertas. Lo previsto no es stock: se reserva cuando entra a la cámara.</summary>
    /// <param name="productoId">Solo ese producto.</param>
    [HttpGet("disponibilidad"), Authorize(Policy = "catalogo.consultar")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> Disponibilidad(Guid? productoId) => Ok(await Calcular(productoId));

    /// <summary>Lo que falta producir para cumplir los pedidos confirmados, por producto y con sus pedidos, del más urgente al
    /// menos. Cuando la planta registra la entrada física, el sistema lo reserva solo para estos pedidos en ese orden.</summary>
    [HttpGet("por-producir"), Authorize(Policy = "produccion.consultar")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> PorProducir()
    {
        var pendientes = await Pendientes(null);
        var disponibilidad = (await Calcular(null)).ToDictionary(x => x.ProductoId);
        return Ok(pendientes.GroupBy(x => x.ProductoId).Select(g => new
        {
            ProductoId = g.Key,
            Producto = g.First().Producto,
            Unidad = g.First().Unidad,
            Falta = g.Sum(x => x.Falta),
            Disponible = disponibilidad.TryGetValue(g.Key, out var d) ? d.Disponible : 0,
            EnProduccion = d?.EnProduccion ?? 0,
            ParaProducir = Math.Max(0, g.Sum(x => x.Falta) - (d?.EnProduccion ?? 0)),
            Pedidos = g.OrderBy(x => x.FechaComprometida).ThenBy(x => x.Pedido).Select(x => new
            {
                x.PedidoId,
                x.Pedido,
                x.Cliente,
                x.FechaComprometida,
                x.Cantidad,
                x.Reservado,
                x.Falta
            })
        }).OrderBy(x => x.Pedidos.Min(p => p.FechaComprometida)).ThenBy(x => x.Producto));
    }

    /// <summary>Reparte el stock libre entre los pedidos que esperan, del más urgente al menos urgente. Devuelve lo reservado.</summary>
    [HttpPost("por-producir/reservar"), Authorize(Policy = "inventario.administrar")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> ReservarDisponible() => Ok(await inventario.ReservarDisponible());

    public record DisponibilidadProducto(Guid ProductoId, string Codigo, string Producto, string Unidad, decimal Fisico,
        decimal Reservado, decimal Disponible, decimal PorProducir, decimal EnProduccion);

    private record LineaPendiente(Guid ProductoId, string Producto, string Unidad, Guid PedidoId, string Pedido, string Cliente,
        DateTime FechaComprometida, decimal Cantidad, decimal Reservado, decimal Falta);

    private async Task<List<DisponibilidadProducto>> Calcular(Guid? productoId)
    {
        var ahora = DateTime.UtcNow;
        var productos = await db.Productos.AsNoTracking().Vigentes().Where(x => x.Activo && (productoId == null || x.Id == productoId))
            .OrderBy(x => x.Nombre).Select(x => new { x.Id, x.Codigo, x.Nombre, x.UnidadVenta }).ToListAsync();
        var existencias = await (from e in db.Existencias.AsNoTracking()
                                 join l in db.Lotes on e.LoteId equals l.Id
                                 where l.EliminadoEn == null && l.Estado == EstadoLote.APTO && l.Vencimiento > ahora
                                     && (productoId == null || e.ProductoId == productoId)
                                 select new { e.Id, e.ProductoId, e.CantidadFisica }).ToListAsync();
        var ids = existencias.Select(x => x.Id).ToArray();
        var reservas = await db.Reservas.AsNoTracking().Where(x => ids.Contains(x.ExistenciaId) && x.Estado == EstadoReserva.ACTIVA)
            .Select(x => new { x.ExistenciaId, x.Cantidad }).ToListAsync();
        var previstas = await (from p in db.PrevisionesProducto.AsNoTracking()
                               join o in db.OrdenesProduccion on p.OrdenProduccionId equals o.Id
                               where o.EliminadoEn == null && (o.Estado == EstadoOrdenProduccion.PLANIFICADA || o.Estado == EstadoOrdenProduccion.EN_PROCESO)
                                   && (productoId == null || p.ProductoId == productoId)
                               select new { p.ProductoId, p.CantidadEstimada }).ToListAsync();
        var pendientes = await Pendientes(productoId);
        return productos.Select(p =>
        {
            var propias = existencias.Where(e => e.ProductoId == p.Id).ToList();
            var fisico = propias.Sum(e => e.CantidadFisica);
            var reservado = reservas.Where(r => propias.Any(e => e.Id == r.ExistenciaId)).Sum(r => r.Cantidad);
            return new DisponibilidadProducto(p.Id, p.Codigo, p.Nombre, p.UnidadVenta, fisico, reservado, Math.Max(0, fisico - reservado),
                pendientes.Where(x => x.ProductoId == p.Id).Sum(x => x.Falta), previstas.Where(x => x.ProductoId == p.Id).Sum(x => x.CantidadEstimada));
        }).ToList();
    }

    /// <summary>Líneas de pedidos confirmados, que todavía no salieron, con cantidad sin reservar.</summary>
    private async Task<List<LineaPendiente>> Pendientes(Guid? productoId)
    {
        var lineas = await db.DetallesPedido.AsNoTracking()
            .Where(x => x.Estado != EstadoDetalle.CANCELADO && x.Pedido.EstadoComercial == EstadoComercial.CONFIRMADO && x.Pedido.EliminadoEn == null
                && (productoId == null || x.ProductoId == productoId)
                && !db.Entregas.Any(e => e.PedidoId == x.PedidoId && e.Estado != EstadoEntrega.CANCELADA))
            .Select(x => new
            {
                x.Id,
                x.ProductoId,
                Producto = x.Producto.Nombre,
                x.Unidad,
                x.PedidoId,
                Pedido = x.Pedido.Codigo,
                Cliente = x.Pedido.Cliente.Nombre,
                x.Pedido.FechaComprometida,
                x.CantidadConfirmada
            }).ToListAsync();
        var ids = lineas.Select(x => x.Id).ToArray();
        var reservas = await db.Reservas.AsNoTracking().Where(x => ids.Contains(x.DetallePedidoId) && x.Estado == EstadoReserva.ACTIVA)
            .Select(x => new { x.DetallePedidoId, x.Cantidad }).ToListAsync();
        return lineas.Select(x =>
        {
            var reservado = reservas.Where(r => r.DetallePedidoId == x.Id).Sum(r => r.Cantidad);
            return new LineaPendiente(x.ProductoId, x.Producto, x.Unidad, x.PedidoId, x.Pedido, x.Cliente, x.FechaComprometida,
                x.CantidadConfirmada, reservado, Math.Max(0, x.CantidadConfirmada - reservado));
        }).Where(x => x.Falta > 0).ToList();
    }
}
