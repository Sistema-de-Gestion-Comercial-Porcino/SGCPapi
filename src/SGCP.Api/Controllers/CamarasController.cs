using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SGCP.Api.Contratos.Peticiones;
using SGCP.Api.Servicios;

namespace SGCP.Api.Controllers;

/// <summary>Cámaras y lugares de almacén. Lectura con inventario.consultar, escritura con inventario.administrar y
/// eliminación con registros.eliminar.</summary>
[ApiController, Route("api/v1/camaras"), Authorize(Policy = "inventario.consultar")]
public class CamarasController(ServicioCamaras servicio) : ControllerBase
{
    /// <summary>Cámaras vigentes con su ocupación. <paramref name="busqueda"/> busca por código o nombre sin distinguir
    /// mayúsculas ni tildes.</summary>
    [HttpGet]
    public async Task<IActionResult> Listar(bool? activa, string? busqueda, int pagina = 1, int tamanoPagina = 20) =>
        Ok(await servicio.Listar(activa, busqueda, pagina, tamanoPagina));

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Ver(Guid id) => Ok(await servicio.Buscar(id));

    /// <summary>Kg ocupados y libres, porcentaje de la capacidad, unidades aparte y los lotes que contiene.</summary>
    [HttpGet("{id:guid}/ocupacion")]
    public async Task<IActionResult> Ocupacion(Guid id) => Ok(await servicio.Ocupacion(id));

    [HttpPost, Authorize(Policy = "inventario.administrar")]
    public async Task<IActionResult> Crear(CamaraPeticion p) => StatusCode(201, new { Id = await servicio.Crear(p) });

    [HttpPut("{id:guid}"), Authorize(Policy = "inventario.administrar")]
    public async Task<IActionResult> Editar(Guid id, CamaraPeticion p) => Ok(new { Id = await servicio.Editar(id, p) });

    [HttpPost("{id:guid}/estado"), Authorize(Policy = "inventario.administrar")]
    public async Task<IActionResult> Estado(Guid id, EstadoPeticion p)
    {
        await servicio.CambiarEstado(id, p.Activo);
        return NoContent();
    }

    /// <summary>Borrado físico si nunca tuvo existencias ni controles; lógico si tiene historial; rechazo con stock.</summary>
    [HttpDelete("{id:guid}"), Authorize(Policy = "registros.eliminar")]
    public async Task<IActionResult> Eliminar(Guid id, string? motivo) => Ok(await servicio.Eliminar(id, motivo));
}
