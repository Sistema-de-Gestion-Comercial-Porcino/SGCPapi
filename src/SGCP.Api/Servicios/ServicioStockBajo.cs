using Microsoft.EntityFrameworkCore;
using SGCP.Api.Comun;
using SGCP.Api.Datos;
using SGCP.Api.Dominio.Enumeraciones;
namespace SGCP.Api.Servicios;

/// <summary>Un producto con stock mínimo cuyo disponible quedó por debajo.</summary>
public record ProductoStockBajo(Guid ProductoId, string Codigo, string Nombre, string Unidad, decimal Minimo,
    decimal Fisico, decimal Reservado, decimal Disponible, decimal Falta, decimal EnProduccion, bool Agotado);

/// <summary>
/// Stock bajo: el disponible (físico de lotes aptos y vigentes menos lo reservado) frente al mínimo de cada producto.
/// Lo usan la lista de Almacén, el tablero y el contador del menú: una sola cuenta para los tres.
/// </summary>
public class ServicioStockBajo(SgcpContext db, TimeProvider reloj)
{
    public async Task<IReadOnlyList<ProductoStockBajo>> Consultar(CancellationToken ct = default)
    {
        var ahora = reloj.GetUtcNow().UtcDateTime;
        var productos = await db.Productos.AsNoTracking().Vigentes()
            .Where(x => x.Activo && x.StockMinimo != null && x.StockMinimo > 0)
            .Select(x => new { x.Id, x.Codigo, x.Nombre, x.UnidadVenta, Minimo = x.StockMinimo!.Value }).ToListAsync(ct);
        if (productos.Count == 0)
            return [];
        var ids = productos.Select(x => x.Id).ToArray();
        var existencias = await (from e in db.Existencias.AsNoTracking()
                                 join l in db.Lotes.AsNoTracking() on e.LoteId equals l.Id
                                 where ids.Contains(e.ProductoId) && l.EliminadoEn == null && l.Estado == EstadoLote.APTO && l.Vencimiento > ahora && e.CantidadFisica > 0
                                 select new { e.Id, e.ProductoId, e.CantidadFisica }).ToListAsync(ct);
        var idsExistencias = existencias.Select(x => x.Id).ToArray();
        var reservas = await db.Reservas.AsNoTracking()
            .Where(r => idsExistencias.Contains(r.ExistenciaId) && r.Estado == EstadoReserva.ACTIVA && r.EliminadoEn == null)
            .Select(r => new { r.ExistenciaId, r.Cantidad }).ToListAsync(ct);
        var productoDe = existencias.ToDictionary(x => x.Id, x => x.ProductoId);
        var fisico = existencias.GroupBy(x => x.ProductoId).ToDictionary(g => g.Key, g => g.Sum(x => x.CantidadFisica));
        var reservado = reservas.GroupBy(x => productoDe[x.ExistenciaId]).ToDictionary(g => g.Key, g => g.Sum(x => x.Cantidad));
        // Lo que ya viene en camino: órdenes planificadas o en proceso con previsión de ese producto.
        var enProduccion = (await (from pr in db.PrevisionesProducto.AsNoTracking()
                                   join o in db.OrdenesProduccion.AsNoTracking() on pr.OrdenProduccionId equals o.Id
                                   where ids.Contains(pr.ProductoId) && (o.Estado == EstadoOrdenProduccion.PLANIFICADA || o.Estado == EstadoOrdenProduccion.EN_PROCESO)
                                   select new { pr.ProductoId, pr.CantidadEstimada }).ToListAsync(ct))
            .GroupBy(x => x.ProductoId).ToDictionary(g => g.Key, g => g.Sum(x => x.CantidadEstimada));
        return productos.Select(p =>
            {
                var f = fisico.GetValueOrDefault(p.Id);
                var r = reservado.GetValueOrDefault(p.Id);
                var d = Math.Max(0, f - r);
                return new ProductoStockBajo(p.Id, p.Codigo, p.Nombre, p.UnidadVenta, p.Minimo, f, r, d, p.Minimo - d, enProduccion.GetValueOrDefault(p.Id), d <= 0);
            })
            .Where(x => x.Disponible < x.Minimo)
            .OrderByDescending(x => x.Agotado).ThenByDescending(x => x.Falta / x.Minimo).ThenBy(x => x.Nombre).ToArray();
    }
}
