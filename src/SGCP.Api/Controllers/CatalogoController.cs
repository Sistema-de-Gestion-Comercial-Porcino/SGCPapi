using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SGCP.Api.Comun;
using SGCP.Api.Contratos.Peticiones;
using SGCP.Api.Contratos.Respuestas;
using SGCP.Api.Datos;
using SGCP.Api.Seguridad;
using SGCP.Api.Servicios;
namespace SGCP.Api.Controllers;

/// <summary>
/// Sprint 6 · Catálogo sin señal: la app del dueño descarga el catálogo, lo edita sin conexión y sube cada cambio cuando
/// vuelve la señal. Ver <see cref="ServicioCambiosCatalogo"/>.
/// </summary>
[ApiController, Route("api/v1/catalogo"), Authorize(Policy = "catalogo.administrar")]
[ProducesResponseType(typeof(ErrorRespuesta), StatusCodes.Status401Unauthorized)]
[ProducesResponseType(typeof(ErrorRespuesta), StatusCodes.Status403Forbidden)]
public class CatalogoController(SgcpContext db, ServicioCambiosCatalogo cambios, ActorActual actor, TimeProvider reloj) : ControllerBase
{
    /// <summary>Todo lo que la app guarda para editar sin señal: productos con su versión, precio y fotos, y las clasificaciones activas.</summary>
    /// <remarks>PrecioBase es el último precio abierto (aunque esté programado): la app lo manda como PrecioAntes al subir un precio.</remarks>
    [HttpGet("sin-senal")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> Descargar()
    {
        var ahora = reloj.GetUtcNow().UtcDateTime;
        var costos = actor.Tiene("costos.consultar");
        var productos = await db.Productos.AsNoTracking().Vigentes().OrderBy(x => x.Nombre).Take(1000).Select(x => new
        {
            x.Id, x.Codigo, x.Nombre, x.Presentacion, x.UnidadVenta, x.Descripcion, x.Activo, x.ClasificacionProductoId,
            Clasificacion = x.ClasificacionProducto.Nombre, x.Version, x.ModificadoEn,
            Vigente = x.Precios.Where(p => p.EliminadoEn == null && p.VigenteDesde <= ahora && (p.VigenteHasta == null || p.VigenteHasta > ahora))
                .Select(p => new { p.PrecioVenta, CostoReferencia = costos ? (decimal?)p.CostoReferencia : null, p.VigenteDesde }).FirstOrDefault(),
            Ultimo = x.Precios.Where(p => p.EliminadoEn == null).OrderByDescending(p => p.VigenteDesde)
                .Select(p => new { p.PrecioVenta, p.VigenteDesde }).FirstOrDefault(),
            Fotos = db.FotosProducto.Where(f => f.ProductoId == x.Id).OrderBy(f => f.Orden).ThenBy(f => f.SubidaEn).Select(f => f.Id).ToList()
        }).ToListAsync();
        var clasificaciones = await db.ClasificacionesProducto.AsNoTracking().Vigentes().Where(x => x.Activo).OrderBy(x => x.Nombre)
            .Select(x => new { x.Id, x.Codigo, x.Nombre, x.Familia }).ToListAsync();
        return Ok(new
        {
            Descargado = ahora,
            PlazoHoras = (int)ServicioCambiosCatalogo.Plazo.TotalHours,
            PuedePrecios = actor.Tiene("costos.administrar"),
            Clasificaciones = clasificaciones,
            Productos = productos.Select(x => new
            {
                x.Id, x.Codigo, x.Nombre, x.Presentacion, x.UnidadVenta, x.Descripcion, x.Activo, x.ClasificacionProductoId, x.Clasificacion,
                x.Version, x.ModificadoEn,
                PrecioVenta = x.Vigente?.PrecioVenta, CostoReferencia = x.Vigente?.CostoReferencia,
                PrecioBase = x.Ultimo?.PrecioVenta,
                PrecioProgramado = x.Ultimo is not null && x.Ultimo.VigenteDesde > ahora ? new { x.Ultimo.PrecioVenta, Desde = x.Ultimo.VigenteDesde } : null,
                x.Fotos
            })
        });
    }

    /// <summary>Sube un cambio hecho sin señal (crear, editar o precio). Repetirlo con la misma clave no lo aplica dos veces.</summary>
    /// <response code="200">Estado APLICADO, YA_APLICADO, CONFLICTO (no se aplicó; trae los valores en choque) o CONFIRMAR (esperó más de 12 horas).</response>
    /// <response code="400">Datos inválidos: el cambio no se puede aplicar tal como está.</response>
    /// <response code="404">El producto ya no existe.</response>
    /// <response code="409">Regla del catálogo (código repetido, producto eliminado, clave reutilizada…).</response>
    [HttpPost("cambios")]
    [ProducesResponseType(typeof(CambioCatalogoRespuesta), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErrorRespuesta), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ErrorRespuesta), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ErrorRespuesta), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Subir(CambioCatalogoPeticion p) => Ok(await cambios.Aplicar(p));
}
