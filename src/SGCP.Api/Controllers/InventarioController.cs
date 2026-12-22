using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SGCP.Api.Comun;
using SGCP.Api.Contratos.Peticiones;
using SGCP.Api.Contratos.Respuestas;
using SGCP.Api.Datos;
using SGCP.Api.Dominio.Entidades;
using SGCP.Api.Dominio.Enumeraciones;
using SGCP.Api.Servicios;

namespace SGCP.Api.Controllers;


[ApiController, Route("api/v1"), Authorize(Policy = "inventario.consultar")]
public class InventarioController(SgcpContext db, ServicioInventario servicio, ServicioStockBajo stockBajo) : ControllerBase
{
    /// <summary>Productos cuyo disponible quedó por debajo de su stock mínimo, los agotados primero.</summary>
    [HttpGet("inventario/stock-bajo")]
    [ProducesResponseType(typeof(IReadOnlyList<ProductoStockBajo>), StatusCodes.Status200OK)]
    public async Task<IActionResult> StockBajo(CancellationToken ct) => Ok(await stockBajo.Consultar(ct));

    [HttpGet("lotes")]
    public async Task<IActionResult> Lotes(Guid? id, string? ids, EstadoLote? estado, bool? sinPesaje, int pagina = 1, int tamanoPagina = 20)
    {
        // ids, estado y sinPesaje: para que una pantalla pida solo los lotes que muestra o los que faltan pesar,
        // no todos los lotes de la historia.
        var lista = Consultas.Ids(ids);
        return Ok(await db.Lotes.AsNoTracking().Vigentes().Where(x => (id == null || x.Id == id) && (lista == null || lista.Contains(x.Id))
                && (estado == null || x.Estado == estado)
                && (sinPesaje != true || !db.Pesajes.Any(p => p.LoteId == x.Id && p.EliminadoEn == null))).OrderByDescending(x => x.FechaProduccion).ThenBy(x => x.Id).Paginar(pagina, tamanoPagina));
    }

    [HttpGet("existencias")]
    public async Task<IActionResult> Existencias(Guid? productoId, Guid? camaraId, Guid? id, int pagina = 1, int tamanoPagina = 20)
    {
        var ahora = DateTime.UtcNow;
        var q = from e in db.Existencias.AsNoTracking()
                join l in db.Lotes on e.LoteId equals l.Id
                join p in db.Productos on e.ProductoId equals p.Id
                where (productoId == null || e.ProductoId == productoId) && (camaraId == null || e.CamaraId == camaraId) && (id == null || e.Id == id) && l.EliminadoEn == null
                orderby p.Nombre, l.Codigo
                select new
                {
                    e.Id,
                    e.ProductoId,
                    Producto = p.Nombre,
                    e.LoteId,
                    Lote = l.Codigo,
                    l.Unidad,
                    e.Ubicacion,
                    e.CamaraId,
                    CamaraNombre = db.Camaras.Where(c => c.Id == e.CamaraId).Select(c => c.Nombre).FirstOrDefault(),
                    e.CantidadFisica,
                    l.Estado,
                    l.Vencimiento,
                    l.Procedencia,
                    Orden = db.OrdenesProduccion.Where(o => o.Id == l.OrdenProduccionId).Select(o => o.Codigo).FirstOrDefault(),
                    Ingreso = db.EntradasInventario.Where(i => i.ExistenciaId == e.Id).Select(i => (DateTime?)i.Fecha).FirstOrDefault(),
                    IngresoResponsableId = db.EntradasInventario.Where(i => i.ExistenciaId == e.Id).Select(i => (Guid?)i.ResponsableId).FirstOrDefault(),
                    Reservada = db.Reservas.Where(r => r.ExistenciaId == e.Id && r.Estado == EstadoReserva.ACTIVA).Sum(r => (decimal?)r.Cantidad) ?? 0,
                    Disponible = l.Estado == EstadoLote.APTO && l.Vencimiento > ahora ? e.CantidadFisica -
                        (db.Reservas.Where(r => r.ExistenciaId == e.Id && r.Estado == EstadoReserva.ACTIVA).Sum(r => (decimal?)r.Cantidad) ?? 0) : 0
                };
        return Ok(await q.Paginar(pagina, tamanoPagina));
    }

    [HttpPost("lotes/externos"), Authorize(Policy = "inventario.administrar")]
    public async Task<IActionResult> Externo(LoteExternoPeticion p) => StatusCode(201, new { Id = await servicio.LoteExterno(p) });

    [HttpDelete("lotes/{id:guid}"), Authorize(Policy = "registros.eliminar")]
    public async Task<IActionResult> EliminarLote(Guid id, string? motivo) => Ok(await servicio.EliminarLote(id, motivo));

    [HttpPost("lotes/{id:guid}/rechazar"), Authorize(Policy = "produccion.administrar")]
    public async Task<IActionResult> Rechazar(Guid id, MotivoPeticion p)
    {
        await servicio.RechazarLote(id, p.Motivo);
        return NoContent();
    }

    [HttpGet("pesajes")]
    public async Task<IActionResult> Pesajes(Guid? loteId, Guid? id, bool? sinEntrada, string? busqueda, DateOnly? desde, DateOnly? hasta,
        int pagina = 1, int tamanoPagina = 20)
    {
        var b = Consultas.Texto(busqueda);
        var (inicio, fin) = Consultas.Rango(desde, hasta);
        return Ok(await db.Pesajes.AsNoTracking().Vigentes().Where(x => (loteId == null || x.LoteId == loteId) && (id == null || x.Id == id)
                && (sinEntrada != true || !db.EntradasInventario.Any(e => e.PesajeId == x.Id && !e.Anulada && e.EliminadoEn == null))
                && (inicio == null || x.Fecha >= inicio) && (fin == null || x.Fecha < fin)
                && (b == null || db.Lotes.Any(l => l.Id == x.LoteId && l.Codigo.Contains(b))
                    || db.Productos.Any(pr => pr.Id == x.ProductoId && (pr.Nombre.Contains(b) || pr.Codigo.Contains(b)))))
            .OrderByDescending(x => x.Fecha).ThenBy(x => x.Id).Paginar(pagina, tamanoPagina));
    }

    [HttpPost("pesajes"), Authorize(Policy = "inventario.administrar")]
    public async Task<IActionResult> Pesar(PesajePeticion p) => StatusCode(201, new { Id = await servicio.Pesar(p) });

    [HttpDelete("pesajes/{id:guid}"), Authorize(Policy = "registros.eliminar")]
    public async Task<IActionResult> EliminarPesaje(Guid id, string? motivo) => Ok(await servicio.EliminarPesaje(id, motivo));

    [HttpGet("entradas-inventario")]
    public async Task<IActionResult> Entradas(Guid? id, Guid? pesajeId, string? pesajeIds, string? busqueda, bool? anulada, DateOnly? desde, DateOnly? hasta,
        int pagina = 1, int tamanoPagina = 20)
    {
        var pesajes = Consultas.Ids(pesajeIds);
        var b = Consultas.Texto(busqueda);
        var (inicio, fin) = Consultas.Rango(desde, hasta);
        return Ok(await db.EntradasInventario.AsNoTracking().Vigentes().Where(x => (id == null || x.Id == id) && (pesajeId == null || x.PesajeId == pesajeId)
            && (pesajes == null || pesajes.Contains(x.PesajeId)) && (anulada == null || x.Anulada == anulada)
            && (inicio == null || x.Fecha >= inicio) && (fin == null || x.Fecha < fin)
            && (b == null || db.Lotes.Any(l => l.Id == x.LoteId && l.Codigo.Contains(b))
                || db.Productos.Any(pr => pr.Id == x.ProductoId && (pr.Nombre.Contains(b) || pr.Codigo.Contains(b)))))
            .OrderByDescending(x => x.Fecha).ThenBy(x => x.Id).Paginar(pagina, tamanoPagina));
    }

    [HttpPost("entradas-inventario"), Authorize(Policy = "inventario.administrar")]
    public async Task<IActionResult> Entrada(EntradaPeticion p) => StatusCode(201, new { Id = await servicio.Entrada(p) });

    [HttpPost("entradas-inventario/{id:guid}/anular"), Authorize(Policy = "inventario.administrar")]
    public async Task<IActionResult> Anular(Guid id, MotivoPeticion p)
    {
        await servicio.AnularEntrada(id, p.Motivo);
        return NoContent();
    }

    [HttpDelete("entradas-inventario/{id:guid}"), Authorize(Policy = "registros.eliminar")]
    public async Task<IActionResult> EliminarEntrada(Guid id, string? motivo) => Ok(await servicio.EliminarEntrada(id, motivo));

    /// <summary>Lista las reservas de stock vigentes.</summary>
    /// <param name="detallePedidoId">Línea del pedido que reservó.</param>
    /// <param name="id">Una reserva en particular.</param>
    /// <param name="pedidosEnCurso">Solo las reservas de pedidos confirmados que todavía no salieron (los de «Pedidos por preparar»),
    /// no las de toda la historia.</param>
    /// <param name="pagina">Página desde 1.</param>
    /// <param name="tamanoPagina">10, 20, 50 o 100.</param>
    [HttpGet("reservas")]
    public async Task<IActionResult> Reservas(Guid? detallePedidoId, Guid? id, bool? pedidosEnCurso, int pagina = 1, int tamanoPagina = 20) =>
        Ok(await db.Reservas.AsNoTracking().Vigentes().Where(x => (detallePedidoId == null || x.DetallePedidoId == detallePedidoId) && (id == null || x.Id == id))
            .Where(x => pedidosEnCurso != true || db.DetallesPedido.Any(d => d.Id == x.DetallePedidoId && db.Pedidos.Any(p => p.Id == d.PedidoId
                && p.EstadoComercial == EstadoComercial.CONFIRMADO && !db.Entregas.Any(e => e.PedidoId == p.Id && e.Estado != EstadoEntrega.PREPARADA))))
            .OrderByDescending(x => x.Fecha).ThenBy(x => x.Id).Paginar(pagina, tamanoPagina));

    [HttpPost("reservas"), Authorize(Policy = "inventario.administrar")]
    public async Task<IActionResult> Reservar(ReservaPeticion p) => StatusCode(201, new { Id = await servicio.Reservar(p) });

    [HttpPost("reservas/{id:guid}/liberar"), Authorize(Policy = "inventario.administrar")]
    public async Task<IActionResult> Liberar(Guid id, MotivoPeticion p)
    {
        await servicio.Liberar(id, p.Motivo);
        return NoContent();
    }

    [HttpDelete("reservas/{id:guid}"), Authorize(Policy = "registros.eliminar")]
    public async Task<IActionResult> EliminarReserva(Guid id, string? motivo) => Ok(await servicio.EliminarReserva(id, motivo));

    [HttpGet("movimientos-stock")]
    public async Task<IActionResult> Movimientos(Guid? existenciaId, string? busqueda, DateOnly? desde, DateOnly? hasta, int pagina = 1, int tamanoPagina = 20)
    {
        var b = Consultas.Texto(busqueda);
        var (inicio, fin) = Consultas.Rango(desde, hasta);
        return Ok(await db.MovimientosStock.AsNoTracking().Where(x => (existenciaId == null || x.ExistenciaId == existenciaId)
                && (inicio == null || x.Fecha >= inicio) && (fin == null || x.Fecha < fin)
                && (b == null || x.Tipo.Contains(b) || x.Motivo.Contains(b) || db.Usuarios.Any(u => u.Id == x.ResponsableId && u.Nombre.Contains(b))))
            .OrderByDescending(x => x.Fecha).ThenBy(x => x.Id).Paginar(pagina, tamanoPagina));
    }

    /// <summary>Lista incidencias. El filtro resuelta es opcional.</summary>
    /// <param name="resuelta">Si se indica, solo devuelve las resueltas o las pendientes.</param>
    /// <param name="id">Una incidencia en particular.</param>
    /// <param name="pagina">Página desde 1.</param>
    /// <param name="tamanoPagina">10, 20, 50 o 100.</param>
    [HttpGet("incidencias")]
    [ProducesResponseType(typeof(ResultadoPaginado<Incidencia>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Incidencias(bool? resuelta, Guid? id, int pagina = 1, int tamanoPagina = 20) =>
        Ok(await db.Incidencias.AsNoTracking().Vigentes().Where(x => (resuelta == null || x.Resuelta == resuelta) && (id == null || x.Id == id))
            .OrderByDescending(x => x.Fecha).ThenBy(x => x.Id).Paginar(pagina, tamanoPagina));

    /// <summary>Elimina una incidencia resuelta (va a la papelera). Una abierta responde INCIDENCIA_ABIERTA.</summary>
    [HttpDelete("incidencias/{id:guid}"), Authorize(Policy = "registros.eliminar")]
    public async Task<IActionResult> EliminarIncidencia(Guid id, string? motivo) => Ok(await servicio.EliminarIncidencia(id, motivo));

    /// <summary>Registra la resolución de una incidencia sin rehabilitar el animal ni el lote.</summary>
    /// <param name="id">Incidencia.</param>
    /// <param name="p">Motivo de la resolución.</param>
    /// <response code="200">Incidencia resuelta.</response>
    /// <response code="400">Ya estaba resuelta o el motivo está vacío.</response>
    /// <response code="404">No existe la incidencia.</response>
    [HttpPost("incidencias/{id:guid}/resolver"), Authorize(Policy = "produccion.administrar")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErrorRespuesta), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ErrorRespuesta), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> ResolverIncidencia(Guid id, MotivoPeticion p)
    {
        await servicio.ResolverIncidencia(id, p.Motivo);
        return Ok(new { Id = id });
    }
}

[ApiController, Route("api/v1/controles-frio"), Authorize(Policy = "frio.administrar")]
public class FrioController(SgcpContext db, ServicioInventario servicio, SGCP.Api.Seguridad.ActorActual actor) : ControllerBase
{
    /// <summary>Lecturas de frío. Cada una trae su cámara (si se eligió de la lista) y <c>FueraDeRango</c>: la temperatura
    /// quedó fuera del rango de esa cámara. Las lecturas sin cámara o de cámaras AMBIENTE nunca están fuera de rango.</summary>
    [HttpGet]
    public async Task<IActionResult> Listar(Guid? id, string? busqueda, EvaluacionFrio? evaluacion, DateOnly? desde, DateOnly? hasta,
        int pagina = 1, int tamanoPagina = 20)
    {
        var b = Consultas.Texto(busqueda);
        var (inicio, fin) = Consultas.Rango(desde, hasta);
        return Ok(await (from x in db.ControlesFrio.AsNoTracking().Vigentes()
                  where (id == null || x.Id == id) && (actor.Tiene("inventario.administrar") || db.Entregas.Any(e => e.Id == x.EntregaId && e.ResponsableId == actor.Id))
                  where (evaluacion == null || x.Evaluacion == evaluacion) && (inicio == null || x.Fecha >= inicio) && (fin == null || x.Fecha < fin)
                  join c in db.Camaras on x.CamaraId equals c.Id into cs
                  from c in cs.DefaultIfEmpty()
                  where b == null || x.Ubicacion.Contains(b) || x.Observacion.Contains(b) || (c != null && (c.Nombre.Contains(b) || c.Codigo.Contains(b)))
                      || db.Lotes.Any(l => l.Id == x.LoteId && l.Codigo.Contains(b)) || db.Usuarios.Any(u => u.Id == x.ResponsableId && u.Nombre.Contains(b))
                  orderby x.Fecha descending, x.Id
                  select new
                  {
                      x.Id,
                      x.EntregaId,
                      x.LoteId,
                      x.ResponsableId,
                      x.Unidad,
                      x.Temperatura,
                      x.Ubicacion,
                      x.Evaluacion,
                      x.Observacion,
                      x.Fecha,
                      x.InicioFalla,
                      x.CamaraId,
                      Camara = c == null ? null : c.Nombre,
                      TemperaturaMinima = c == null ? null : c.TemperaturaMinima,
                      TemperaturaMaxima = c == null ? null : c.TemperaturaMaxima,
                      FueraDeRango = c != null && c.TemperaturaMinima != null && c.TemperaturaMaxima != null
                          && (x.Temperatura < c.TemperaturaMinima || x.Temperatura > c.TemperaturaMaxima)
                  }).Paginar(pagina, tamanoPagina));
    }

    [HttpPost]
    public async Task<IActionResult> Crear(FrioPeticion p) => StatusCode(201, new { Id = await servicio.Frio(p) });

    [HttpDelete("{id:guid}"), Authorize(Policy = "registros.eliminar")]
    public async Task<IActionResult> Eliminar(Guid id, string? motivo) => Ok(await servicio.EliminarControlFrio(id, motivo));
}
