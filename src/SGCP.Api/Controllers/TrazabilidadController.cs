using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using SGCP.Api.Comun;
using SGCP.Api.Contratos.Respuestas;
using SGCP.Api.Datos;
using SGCP.Api.Dominio.Enumeraciones;
using SGCP.Api.Seguridad;
using SGCP.Api.Servicios;
namespace SGCP.Api.Controllers;

/// <summary>Lo que ve cualquiera que escanea el QR de un producto: lo mismo que un catálogo impreso, sin costos ni stock exacto.</summary>
public record ProductoPublicoRespuesta(Guid Id, string Codigo, string Nombre, string Clasificacion, string Familia, string Presentacion,
    string UnidadVenta, string Descripcion, decimal? Precio, bool Disponible)
{
    /// <summary>Identificadores de las fotos, la portada primero. Se piden a GET fotos/{id}.</summary>
    public IReadOnlyList<Guid> Fotos { get; init; } = [];
    public Guid ClasificacionId { get; init; }
    /// <summary>Sprint 6 · La mejor oferta vigente del producto, si tiene (el precio sigue siendo el base).</summary>
    public OfertaVigente? Oferta { get; init; }
}

/// <summary>
/// Sprint 6 · QR del producto. Cada producto tiene su QR desde que se crea: apunta a /p/{id} de la web. El identificador no cambia
/// aunque se edite el código o el nombre, así que una etiqueta impresa sigue sirviendo. Esta consulta es pública y limitada por IP.
/// </summary>
[ApiController, Route("api/v1/catalogo-publico"), AllowAnonymous, EnableRateLimiting("seguimiento"), Produces("application/json")]
public class CatalogoPublicoController(SgcpContext db, ServicioPromociones promociones) : ControllerBase
{
    /// <summary>
    /// El catálogo de la tienda pública: los productos activos de clasificaciones activas con su precio base vigente, si hay hoy y sus fotos.
    /// Sin costos ni cantidades exactas. Ordenado por clasificación y nombre.
    /// </summary>
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<ProductoPublicoRespuesta>), StatusCodes.Status200OK)]
    public async Task<IReadOnlyList<ProductoPublicoRespuesta>> Listar() => await Consultar(null);

    /// <summary>Nombre, presentación, precio de venta vigente, si hay stock hoy y sus fotos. Un producto inactivo no se muestra.</summary>
    /// <param name="id">Identificador del producto (el que lleva el QR).</param>
    /// <response code="404">El producto no existe o no está a la venta.</response>
    [HttpGet("{id:guid}")]
    [ProducesResponseType(typeof(ProductoPublicoRespuesta), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErrorRespuesta), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ProductoPublicoRespuesta>> Ver(Guid id) =>
        (await Consultar(id)).SingleOrDefault() ?? throw new ReglaException("NO_ENCONTRADO", "Este producto ya no está a la venta.", 404);

    private async Task<IReadOnlyList<ProductoPublicoRespuesta>> Consultar(Guid? id)
    {
        var ahora = DateTime.UtcNow;
        var productos = await db.Productos.AsNoTracking().Vigentes().Where(x => (id == null || x.Id == id) && x.Activo && x.ClasificacionProducto.Activo
                && x.ClasificacionProducto.EliminadoEn == null && x.ClasificacionProducto.Familia != TipoProducto.INSUMO)
            .OrderBy(x => x.ClasificacionProducto.Nombre).ThenBy(x => x.Nombre)
            .Select(x => new
            {
                x.Id, x.Codigo, x.Nombre, Clasificacion = x.ClasificacionProducto.Nombre, x.ClasificacionProductoId, x.ClasificacionProducto.Familia,
                x.Presentacion, x.UnidadVenta, x.Descripcion,
                Precio = x.Precios.Where(r => r.EliminadoEn == null && r.VigenteDesde <= ahora && (r.VigenteHasta == null || r.VigenteHasta > ahora))
                    .Select(r => (decimal?)r.PrecioVenta).FirstOrDefault()
            }).ToListAsync();
        var ids = productos.Select(x => x.Id).ToArray();
        var disponibles = await Trazabilidad.Disponibles(db, ids, ahora);
        var fotos = (await db.FotosProducto.AsNoTracking().Where(f => ids.Contains(f.ProductoId)).OrderBy(f => f.Orden).ThenBy(f => f.SubidaEn)
                .Select(f => new { f.ProductoId, f.Id }).ToListAsync())
            .GroupBy(f => f.ProductoId).ToDictionary(g => g.Key, g => (IReadOnlyList<Guid>)g.Select(f => f.Id).ToArray());
        var ofertas = await promociones.Ofertas(ids);
        return productos.Select(p => new ProductoPublicoRespuesta(p.Id, p.Codigo, p.Nombre, p.Clasificacion,
                p.Familia switch { TipoProducto.CARNE_FRESCA => "Carne fresca", TipoProducto.DERIVADO => "Derivado", _ => "Insumo" }, p.Presentacion,
                p.UnidadVenta, p.Descripcion, p.Precio, disponibles.GetValueOrDefault(p.Id) > 0)
            { Fotos = fotos.GetValueOrDefault(p.Id, []), ClasificacionId = p.ClasificacionProductoId, Oferta = ofertas.GetValueOrDefault(p.Id) }).ToArray();
    }
}

/// <summary>Sprint 6 · La foto de un producto, pública y guardable en caché para siempre (su dirección cambia si cambia la foto).</summary>
[ApiController, Route("api/v1/fotos"), AllowAnonymous]
public class FotosController(SgcpContext db) : ControllerBase
{
    [HttpGet("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Ver(Guid id)
    {
        var foto = await db.FotosProducto.AsNoTracking().Where(x => x.Id == id).Select(x => new { x.Tipo, x.Datos }).SingleOrDefaultAsync();
        if (foto is null)
            return NotFound();
        Response.Headers.CacheControl = "public, max-age=31536000, immutable";
        return File(foto.Datos, foto.Tipo);
    }
}

public record RefProducto(Guid Id, string Codigo, string Nombre);
public record RefAnimal(Guid Id, string Identificacion, string Procedencia, string Proveedor, DateTime FechaIngreso, string? UltimoControl, DateTime? FechaControl);
public record RefOrden(Guid Id, string Codigo, string Tipo, string Estado, DateTime? Inicio, DateTime? Fin, RefAnimal? Animal);
public record RefInsumo(Guid LoteId, string Lote, Guid ProductoId, string Producto, decimal Cantidad, string Unidad);
public record RefLoteResultado(Guid LoteId, string Lote, string Producto);
public record RefUso(Guid OrdenId, string Orden, DateTime Fecha, decimal Cantidad, string Unidad, IReadOnlyList<RefLoteResultado> Resultados);
public record RefPesaje(Guid Id, DateTime Fecha, decimal Neto, string Unidad);
public record RefExistencia(Guid Id, Guid? CamaraId, string? Camara, string Ubicacion, decimal Fisico, decimal Reservado, DateTime? Ingreso);
public record RefReserva(Guid Id, decimal Cantidad, string Estado, DateTime Fecha, Guid PedidoId, string Pedido, string? Cliente, Guid? ClienteId,
    string? Entrega, Guid? NotaVentaId, string? NotaVenta);
public record RefIncidencia(Guid Id, string Motivo, DateTime Fecha, bool Resuelta);
public record RefMovimiento(DateTime Fecha, string Tipo, decimal Cantidad, string Motivo);

/// <summary>De dónde vino un lote y a dónde fue: producto, orden y animal, insumos, pesaje, cámara, reservas, pedidos, entregas y notas.</summary>
public record LoteTrazabilidadRespuesta(Guid Id, string Codigo, string Estado, DateTime FechaProduccion, DateTime Vencimiento, string Unidad,
    string Procedencia, string ReferenciaExterna, RefProducto Producto, RefOrden? Orden, IReadOnlyList<RefInsumo> HechoCon,
    IReadOnlyList<RefUso> UsadoEn, IReadOnlyList<RefPesaje> Pesajes, IReadOnlyList<RefExistencia> Existencias, IReadOnlyList<RefReserva> Reservas,
    IReadOnlyList<RefIncidencia> Incidencias, IReadOnlyList<RefMovimiento> Movimientos, decimal Fisico, decimal Disponible, bool VeReservas);

public record LoteDeProducto(Guid Id, string Codigo, string Estado, DateTime FechaProduccion, DateTime Vencimiento, string Unidad,
    decimal Fisico, decimal Disponible, string Camaras);
public record PedidoDeProducto(Guid PedidoId, string Pedido, string Cliente, DateTime Fecha, string Estado, decimal Cantidad, string Unidad);
public record OrdenDeProducto(Guid OrdenId, string Orden, string Estado, DateTime Fecha, Guid? LoteId, string? Lote, decimal? Cantidad);
/// <summary>Lo que cada perfil ve de un producto además de su ficha. Una lista nula significa que el perfil no tiene ese permiso.</summary>
public record ProductoTrazabilidadRespuesta(Guid ProductoId, decimal? Fisico, decimal? Reservado, decimal? Disponible,
    IReadOnlyList<LoteDeProducto>? Lotes, IReadOnlyList<PedidoDeProducto>? Pedidos, IReadOnlyList<OrdenDeProducto>? Ordenes);

/// <summary>Un lote que cubre una línea del pedido (reservado o ya entregado).</summary>
public record LoteDePedido(Guid DetallePedidoId, Guid LoteId, string Lote, decimal Cantidad, string Estado);

/// <summary>Un resultado del buscador. <c>Tipo</c>: PRODUCTO, LOTE, PEDIDO, COTIZACION, CLIENTE, NOTA_VENTA, ORDEN o ANIMAL.</summary>
public record ResultadoBusqueda(string Tipo, Guid Id, string Codigo, string Titulo, string Detalle);

/// <summary>
/// Sprint 6 · Trazabilidad y navegación: un lote se rastrea hacia atrás (producto, orden, animal, insumos) y hacia adelante (cámara,
/// reservas, pedidos, entregas, notas); el buscador encuentra cualquier referencia por su código. Cada parte respeta los permisos.
/// </summary>
[ApiController, Route("api/v1"), Authorize, Produces("application/json")]
[ProducesResponseType(typeof(ErrorRespuesta), StatusCodes.Status401Unauthorized)]
[ProducesResponseType(typeof(ErrorRespuesta), StatusCodes.Status403Forbidden)]
public class TrazabilidadController(SgcpContext db, ActorActual actor) : ControllerBase
{
    /// <summary>Todo el recorrido de un lote, por identificador o por código.</summary>
    /// <param name="lote">Identificador o código del lote (por ejemplo DEMO-L1).</param>
    /// <response code="404">No hay un lote con ese identificador o código.</response>
    [HttpGet("trazabilidad/lotes/{lote}"), Authorize(Policy = "inventario.consultar")]
    [ProducesResponseType(typeof(LoteTrazabilidadRespuesta), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErrorRespuesta), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<LoteTrazabilidadRespuesta>> Lote(string lote)
    {
        var ahora = DateTime.UtcNow;
        var porId = Guid.TryParse(lote, out var id);
        var codigo = lote.Trim().ToUpperInvariant();
        var l = await db.Lotes.AsNoTracking().Vigentes().Where(x => porId ? x.Id == id : x.Codigo == codigo).SingleOrDefaultAsync()
            ?? throw new ReglaException("NO_ENCONTRADO", "No hay un lote con ese código.", 404);
        var producto = await db.Productos.AsNoTracking().Where(x => x.Id == l.ProductoId).Select(x => new RefProducto(x.Id, x.Codigo, x.Nombre)).SingleAsync();

        RefOrden? orden = null;
        var hechoCon = new List<RefInsumo>();
        if (l.OrdenProduccionId is Guid ordenId)
        {
            var o = await db.OrdenesProduccion.AsNoTracking().SingleAsync(x => x.Id == ordenId);
            RefAnimal? animal = null;
            if (o.AnimalId is Guid animalId)
            {
                var a = await db.Animales.AsNoTracking().SingleAsync(x => x.Id == animalId);
                var control = await db.ControlesSanitarios.AsNoTracking().Vigentes().Where(x => x.AnimalId == animalId)
                    .OrderByDescending(x => x.Fecha).Select(x => new { x.Resultado, x.Fecha }).FirstOrDefaultAsync();
                animal = new RefAnimal(a.Id, a.Identificacion, a.Procedencia, a.Proveedor, a.FechaIngreso, control?.Resultado.ToString(), control?.Fecha);
            }
            orden = new RefOrden(o.Id, o.Codigo, o.Tipo.ToString(), o.Estado.ToString(), o.InicioReal, o.FinReal, animal);
            hechoCon = await (from i in db.InsumosProduccion.AsNoTracking()
                              join e in db.Existencias on i.ExistenciaId equals e.Id
                              join li in db.Lotes on e.LoteId equals li.Id
                              join p in db.Productos on e.ProductoId equals p.Id
                              where i.OrdenProduccionId == ordenId
                              orderby p.Nombre, li.Codigo
                              select new RefInsumo(li.Id, li.Codigo, p.Id, p.Nombre, i.Cantidad, i.Unidad)).ToListAsync();
        }

        var existencias = await db.Existencias.AsNoTracking().Where(x => x.LoteId == l.Id).ToListAsync();
        var idsExistencia = existencias.Select(x => x.Id).ToArray();
        var camaras = await db.Camaras.AsNoTracking().Where(c => existencias.Select(e => e.CamaraId).Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Nombre);
        var reservas = await db.Reservas.AsNoTracking().Vigentes().Where(r => idsExistencia.Contains(r.ExistenciaId)).ToListAsync();
        var ingresos = await db.EntradasInventario.AsNoTracking().Vigentes().Where(x => idsExistencia.Contains(x.ExistenciaId) && !x.Anulada)
            .Select(x => new { x.ExistenciaId, x.Fecha }).ToListAsync();
        var listaExistencias = existencias.Select(e => new RefExistencia(e.Id, e.CamaraId, e.CamaraId is Guid c ? camaras.GetValueOrDefault(c) : null,
            e.Ubicacion, e.CantidadFisica, reservas.Where(r => r.ExistenciaId == e.Id && r.Estado == EstadoReserva.ACTIVA).Sum(r => r.Cantidad),
            ingresos.Where(i => i.ExistenciaId == e.Id).Select(i => (DateTime?)i.Fecha).Min())).ToList();

        var usos = await (from i in db.InsumosProduccion.AsNoTracking()
                          join o in db.OrdenesProduccion on i.OrdenProduccionId equals o.Id
                          where idsExistencia.Contains(i.ExistenciaId)
                          select new { o.Id, o.Codigo, i.Fecha, i.Cantidad, i.Unidad }).ToListAsync();
        var ordenesUso = usos.Select(u => u.Id).Distinct().ToArray();
        var resultados = await (from li in db.Lotes.AsNoTracking()
                                join p in db.Productos on li.ProductoId equals p.Id
                                where li.EliminadoEn == null && li.OrdenProduccionId != null && ordenesUso.Contains(li.OrdenProduccionId.Value)
                                select new { OrdenId = li.OrdenProduccionId!.Value, li.Id, li.Codigo, p.Nombre }).ToListAsync();
        var usadoEn = usos.OrderBy(u => u.Fecha).Select(u => new RefUso(u.Id, u.Codigo, u.Fecha, u.Cantidad, u.Unidad,
            resultados.Where(r => r.OrdenId == u.Id).Select(r => new RefLoteResultado(r.Id, r.Codigo, r.Nombre)).ToList())).ToList();

        var veReservas = actor.Tiene("pedidos.consultar") || actor.Tiene("operacion.consultar") || actor.Tiene("inventario.administrar");
        var listaReservas = new List<RefReserva>();
        if (veReservas && reservas.Count > 0)
        {
            var detalles = reservas.Select(r => r.DetallePedidoId).Distinct().ToArray();
            var pedidos = await (from d in db.DetallesPedido.AsNoTracking()
                                 join p in db.Pedidos on d.PedidoId equals p.Id
                                 join c in db.Clientes on p.ClienteId equals c.Id
                                 where detalles.Contains(d.Id)
                                 select new { DetalleId = d.Id, p.Id, p.Codigo, p.ClienteId, Cliente = c.Nombre }).ToListAsync();
            var idsPedido = pedidos.Select(p => p.Id).Distinct().ToArray();
            var entregas = await db.Entregas.AsNoTracking().Vigentes().Where(e => idsPedido.Contains(e.PedidoId))
                .Select(e => new { e.PedidoId, e.Estado }).ToListAsync();
            var veNotas = actor.Tiene("saldos.consultar");
            var notas = !veNotas ? [] : await db.NotasVenta.AsNoTracking().Where(n => idsPedido.Contains(n.PedidoId) && !n.Anulada)
                .Select(n => new { n.PedidoId, n.Id, n.Codigo }).ToListAsync();
            var veCliente = actor.Tiene("pedidos.consultar") || actor.Tiene("clientes.consultar");
            listaReservas = reservas.OrderByDescending(r => r.Fecha).Select(r =>
            {
                var p = pedidos.First(x => x.DetalleId == r.DetallePedidoId);
                var nota = notas.FirstOrDefault(n => n.PedidoId == p.Id);
                return new RefReserva(r.Id, r.Cantidad, r.Estado.ToString(), r.Fecha, p.Id, p.Codigo, veCliente ? p.Cliente : null,
                    veCliente ? p.ClienteId : null, entregas.FirstOrDefault(e => e.PedidoId == p.Id)?.Estado.ToString(), nota?.Id, nota?.Codigo);
            }).ToList();
        }

        var pesajes = await db.Pesajes.AsNoTracking().Vigentes().Where(x => x.LoteId == l.Id).OrderBy(x => x.Fecha)
            .Select(x => new RefPesaje(x.Id, x.Fecha, x.Neto, x.Unidad)).ToListAsync();
        var incidencias = await db.Incidencias.AsNoTracking().Vigentes().Where(x => x.LoteId == l.Id).OrderByDescending(x => x.Fecha)
            .Select(x => new RefIncidencia(x.Id, x.Motivo, x.Fecha, x.Resuelta)).ToListAsync();
        var movimientos = (await db.MovimientosStock.AsNoTracking().Where(x => idsExistencia.Contains(x.ExistenciaId))
            .Select(x => new RefMovimiento(x.Fecha, x.Tipo, x.Cantidad, x.Motivo)).ToListAsync()).OrderByDescending(x => x.Fecha).Take(50).ToList();

        var fisico = existencias.Sum(e => e.CantidadFisica);
        var reservado = listaExistencias.Sum(e => e.Reservado);
        var disponible = l.Estado == EstadoLote.APTO && l.Vencimiento > ahora ? fisico - reservado : 0;
        return new LoteTrazabilidadRespuesta(l.Id, l.Codigo, l.Estado.ToString(), l.FechaProduccion, l.Vencimiento, l.Unidad, l.Procedencia,
            l.ReferenciaExterna, producto, orden, hechoCon, usadoEn, pesajes, listaExistencias, listaReservas, incidencias, movimientos,
            fisico, disponible, veReservas);
    }

    /// <summary>Lo que cada perfil ve de un producto: stock y lotes (inventario), pedidos recientes (pedidos) y órdenes (producción).</summary>
    /// <param name="id">Identificador del producto.</param>
    /// <response code="404">El producto no existe.</response>
    [HttpGet("trazabilidad/productos/{id:guid}"), Authorize(Policy = "catalogo.consultar")]
    [ProducesResponseType(typeof(ProductoTrazabilidadRespuesta), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErrorRespuesta), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ProductoTrazabilidadRespuesta>> Producto(Guid id)
    {
        if (actor.Comprador)
            throw new ReglaException("SIN_PERMISO", "No tienes acceso a esta operación.", 403);
        if (!await db.Productos.AnyAsync(x => x.Id == id && x.EliminadoEn == null))
            throw new ReglaException("NO_ENCONTRADO", "Producto no encontrado.", 404);
        var ahora = DateTime.UtcNow;
        decimal? fisico = null, reservadoTotal = null, disponibleTotal = null;
        List<LoteDeProducto>? lotes = null;
        if (actor.Tiene("inventario.consultar"))
        {
            var lista = await db.Lotes.AsNoTracking().Vigentes().Where(x => x.ProductoId == id)
                .OrderByDescending(x => x.FechaProduccion).ThenBy(x => x.Id).Take(30).ToListAsync();
            var ids = lista.Select(x => x.Id).ToArray();
            var existencias = await db.Existencias.AsNoTracking().Where(e => ids.Contains(e.LoteId)).ToListAsync();
            var idsExistencia = existencias.Select(e => e.Id).ToArray();
            var reservas = await db.Reservas.AsNoTracking().Vigentes().Where(r => idsExistencia.Contains(r.ExistenciaId) && r.Estado == EstadoReserva.ACTIVA)
                .Select(r => new { r.ExistenciaId, r.Cantidad }).ToListAsync();
            var camaras = await db.Camaras.AsNoTracking().ToDictionaryAsync(c => c.Id, c => c.Nombre);
            lotes = lista.Select(l =>
            {
                var es = existencias.Where(e => e.LoteId == l.Id).ToList();
                var f = es.Sum(e => e.CantidadFisica);
                var r = reservas.Where(x => es.Any(e => e.Id == x.ExistenciaId)).Sum(x => x.Cantidad);
                return new LoteDeProducto(l.Id, l.Codigo, l.Estado.ToString(), l.FechaProduccion, l.Vencimiento, l.Unidad, f,
                    l.Estado == EstadoLote.APTO && l.Vencimiento > ahora ? f - r : 0,
                    string.Join(", ", es.Where(e => e.CamaraId != null && e.CantidadFisica > 0).Select(e => camaras.GetValueOrDefault(e.CamaraId!.Value)).Distinct()));
            }).OrderByDescending(x => x.Fisico > 0).ThenByDescending(x => x.FechaProduccion).ToList();
            var aptos = await Trazabilidad.Stock(db, id, ahora);
            fisico = aptos.Fisico;
            reservadoTotal = aptos.Reservado;
            disponibleTotal = aptos.Fisico - aptos.Reservado;
        }

        List<PedidoDeProducto>? pedidos = null;
        if (actor.Tiene("pedidos.consultar"))
        {
            var filas = await (from d in db.DetallesPedido.AsNoTracking()
                               join p in db.Pedidos on d.PedidoId equals p.Id
                               join c in db.Clientes on p.ClienteId equals c.Id
                               where d.ProductoId == id && p.EliminadoEn == null && d.Estado != EstadoDetalle.CANCELADO
                               orderby p.Fecha descending
                               select new { p.Id, p.Codigo, c.Nombre, p.Fecha, p.EstadoComercial, p.EstadoPreparacion, d.CantidadConfirmada, d.Unidad })
                .Take(12).ToListAsync();
            var ids = filas.Select(x => x.Id).ToArray();
            var entregas = (await db.Entregas.AsNoTracking().Vigentes().Where(e => ids.Contains(e.PedidoId)).Select(e => new { e.PedidoId, e.Estado }).ToListAsync())
                .GroupBy(e => e.PedidoId).ToDictionary(g => g.Key, g => (EstadoEntrega?)g.First().Estado);
            // El estado que ve la persona: confirmado, en preparación, despachado, entregado o cancelado (como en el tablero).
            pedidos = filas.Select(x => new PedidoDeProducto(x.Id, x.Codigo, x.Nombre, x.Fecha,
                ServicioTablero.EstadoPedido(x.EstadoComercial, x.EstadoPreparacion, entregas.GetValueOrDefault(x.Id)), x.CantidadConfirmada, x.Unidad)).ToList();
        }

        List<OrdenDeProducto>? ordenes = null;
        if (actor.Tiene("produccion.consultar"))
            ordenes = await (from r in db.ResultadosProduccion.AsNoTracking()
                             join o in db.OrdenesProduccion on r.OrdenProduccionId equals o.Id
                             join l in db.Lotes on r.LoteId equals l.Id
                             where r.ProductoId == id && o.EliminadoEn == null
                             orderby o.FechaCreacion descending
                             select new OrdenDeProducto(o.Id, o.Codigo, o.Estado.ToString(), o.FechaCreacion, l.Id, l.Codigo, r.CantidadReal))
                .Take(10).ToListAsync();

        return new ProductoTrazabilidadRespuesta(id, fisico, reservadoTotal, disponibleTotal, lotes, pedidos, ordenes);
    }

    /// <summary>De qué lotes sale cada línea de un pedido: las reservas activas y las ya entregadas, no las liberadas.</summary>
    /// <param name="id">Identificador del pedido.</param>
    [HttpGet("trazabilidad/pedidos/{id:guid}/lotes"), Authorize(Policy = "inventario.consultar")]
    [ProducesResponseType(typeof(IReadOnlyList<LoteDePedido>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<LoteDePedido>>> LotesDePedido(Guid id) =>
        await (from r in db.Reservas.AsNoTracking()
               join d in db.DetallesPedido on r.DetallePedidoId equals d.Id
               join e in db.Existencias on r.ExistenciaId equals e.Id
               join l in db.Lotes on e.LoteId equals l.Id
               where d.PedidoId == id && r.EliminadoEn == null && r.Estado != EstadoReserva.LIBERADA
               orderby l.Codigo
               select new LoteDePedido(d.Id, l.Id, l.Codigo, r.Cantidad, r.Estado.ToString())).ToListAsync();

    /// <summary>
    /// Busca una referencia por su código o nombre: productos, lotes, pedidos (también por código de seguimiento), cotizaciones,
    /// clientes, notas de venta, órdenes de producción y animales. Solo devuelve lo que el perfil puede consultar; el comprador,
    /// solo sus pedidos, cotizaciones y notas.
    /// </summary>
    /// <param name="q">Al menos 2 caracteres.</param>
    [HttpGet("buscar")]
    [ProducesResponseType(typeof(IReadOnlyList<ResultadoBusqueda>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<ResultadoBusqueda>>> Buscar(string? q)
    {
        var texto = (q ?? "").Trim();
        if (texto.Length < 2)
            return Array.Empty<ResultadoBusqueda>();
        if (texto.Length > 60)
            texto = texto[..60];
        const int maximo = 8;
        var r = new List<ResultadoBusqueda>();
        var cliente = actor.ClienteId;
        var comprador = actor.Comprador;
        var seguimiento = CodigoSeguimiento.Normalizar(texto);

        if (comprador && cliente is null)
            return r;
        if (comprador || actor.Tiene("pedidos.consultar"))
            r.AddRange(await db.Pedidos.AsNoTracking().Vigentes()
                .Where(x => (!comprador || x.ClienteId == cliente) && (x.Codigo.Contains(texto) || x.Cliente.Nombre.Contains(texto)
                    || (seguimiento.Length >= 6 && x.CodigoSeguimiento == seguimiento)))
                .OrderByDescending(x => x.Fecha).Take(maximo)
                .Select(x => new ResultadoBusqueda("PEDIDO", x.Id, x.Codigo, x.Codigo + " · " + x.Cliente.Nombre, x.EstadoComercial.ToString())).ToListAsync());
        if (comprador || actor.Tiene("cotizaciones.consultar"))
            r.AddRange(await db.Cotizaciones.AsNoTracking().Vigentes()
                .Where(x => (!comprador || x.ClienteId == cliente) && (x.Codigo.Contains(texto) || x.Cliente.Nombre.Contains(texto)))
                .OrderByDescending(x => x.Fecha).Take(maximo)
                .Select(x => new ResultadoBusqueda("COTIZACION", x.Id, x.Codigo, x.Codigo + " · " + x.Cliente.Nombre, x.Estado.ToString())).ToListAsync());
        if (comprador || actor.Tiene("saldos.consultar"))
            r.AddRange(await db.NotasVenta.AsNoTracking()
                .Where(x => (!comprador || x.ClienteId == cliente) && (x.Codigo.Contains(texto) || x.NombreCliente.Contains(texto)))
                .OrderByDescending(x => x.Fecha).Take(maximo)
                .Select(x => new ResultadoBusqueda("NOTA_VENTA", x.Id, x.Codigo, x.Codigo + " · " + x.NombreCliente, x.Anulada ? "ANULADA" : "VIGENTE")).ToListAsync());
        if (comprador)
            return r;

        if (actor.Tiene("catalogo.consultar"))
            r.AddRange(await db.Productos.AsNoTracking().Vigentes().Where(x => x.Codigo.Contains(texto) || x.Nombre.Contains(texto))
                .OrderBy(x => x.Nombre).Take(maximo)
                .Select(x => new ResultadoBusqueda("PRODUCTO", x.Id, x.Codigo, x.Nombre, x.Presentacion + " · " + x.UnidadVenta)).ToListAsync());
        if (actor.Tiene("inventario.consultar"))
            r.AddRange(await (from l in db.Lotes.AsNoTracking()
                              join p in db.Productos on l.ProductoId equals p.Id
                              where l.EliminadoEn == null && (l.Codigo.Contains(texto) || l.ReferenciaExterna.Contains(texto))
                              orderby l.FechaProduccion descending
                              select new ResultadoBusqueda("LOTE", l.Id, l.Codigo, "Lote " + l.Codigo + " · " + p.Nombre, l.Estado.ToString()))
                .Take(maximo).ToListAsync());
        if (actor.Tiene("clientes.consultar"))
            r.AddRange(await db.Clientes.AsNoTracking().Vigentes()
                .Where(x => x.Nombre.Contains(texto) || x.Telefono.Contains(texto) || x.IdentificacionFiscal.Contains(texto))
                .OrderBy(x => x.Nombre).Take(maximo)
                .Select(x => new ResultadoBusqueda("CLIENTE", x.Id, x.IdentificacionFiscal, x.Nombre, x.Tipo)).ToListAsync());
        if (actor.Tiene("produccion.consultar"))
        {
            r.AddRange(await db.OrdenesProduccion.AsNoTracking().Vigentes().Where(x => x.Codigo.Contains(texto))
                .OrderByDescending(x => x.FechaCreacion).Take(maximo)
                .Select(x => new ResultadoBusqueda("ORDEN", x.Id, x.Codigo, "Orden " + x.Codigo, x.Estado.ToString())).ToListAsync());
            r.AddRange(await db.Animales.AsNoTracking().Vigentes().Where(x => x.Identificacion.Contains(texto))
                .OrderByDescending(x => x.FechaIngreso).Take(maximo)
                .Select(x => new ResultadoBusqueda("ANIMAL", x.Id, x.Identificacion, "Animal " + x.Identificacion, x.Estado.ToString())).ToListAsync());
        }
        // Lo que coincide exactamente con el código va primero, para que la web abra directo la ficha.
        return r.OrderByDescending(x => string.Equals(x.Codigo, texto, StringComparison.OrdinalIgnoreCase)).ToList();
    }
}

/// <summary>Cuentas de stock que comparten el QR público y la trazabilidad del producto.</summary>
public static class Trazabilidad
{
    /// <summary>Físico y reservado de los lotes aptos y vigentes de un producto.</summary>
    public static async Task<(decimal Fisico, decimal Reservado)> Stock(SgcpContext db, Guid productoId, DateTime ahora)
    {
        var existencias = await (from e in db.Existencias.AsNoTracking()
                                 join l in db.Lotes on e.LoteId equals l.Id
                                 where e.ProductoId == productoId && l.EliminadoEn == null && l.Estado == EstadoLote.APTO && l.Vencimiento > ahora
                                 select new { e.Id, e.CantidadFisica }).ToListAsync();
        var ids = existencias.Select(e => e.Id).ToArray();
        var reservado = (await db.Reservas.AsNoTracking().Where(r => ids.Contains(r.ExistenciaId) && r.Estado == EstadoReserva.ACTIVA && r.EliminadoEn == null)
            .Select(r => r.Cantidad).ToListAsync()).Sum();
        return (existencias.Sum(e => e.CantidadFisica), reservado);
    }

    /// <summary>Disponible (físico apto y vigente menos reservado) de varios productos en tres consultas.</summary>
    public static async Task<Dictionary<Guid, decimal>> Disponibles(SgcpContext db, IReadOnlyCollection<Guid> productos, DateTime ahora)
    {
        var existencias = await (from e in db.Existencias.AsNoTracking()
                                 join l in db.Lotes on e.LoteId equals l.Id
                                 where productos.Contains(e.ProductoId) && l.EliminadoEn == null && l.Estado == EstadoLote.APTO && l.Vencimiento > ahora && e.CantidadFisica > 0
                                 select new { e.Id, e.ProductoId, e.CantidadFisica }).ToListAsync();
        var ids = existencias.Select(e => e.Id).ToArray();
        var reservas = await db.Reservas.AsNoTracking().Where(r => ids.Contains(r.ExistenciaId) && r.Estado == EstadoReserva.ACTIVA && r.EliminadoEn == null)
            .Select(r => new { r.ExistenciaId, r.Cantidad }).ToListAsync();
        var productoDe = existencias.ToDictionary(e => e.Id, e => e.ProductoId);
        var resultado = existencias.GroupBy(e => e.ProductoId).ToDictionary(g => g.Key, g => g.Sum(e => e.CantidadFisica));
        foreach (var r in reservas)
            resultado[productoDe[r.ExistenciaId]] -= r.Cantidad;
        return resultado;
    }

    public static async Task<decimal> DisponibleProducto(SgcpContext db, Guid productoId, DateTime ahora)
    {
        var (fisico, reservado) = await Stock(db, productoId, ahora);
        return fisico - reservado;
    }
}
