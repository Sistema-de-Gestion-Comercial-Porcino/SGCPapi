using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SGCP.Api.Servicios;

namespace SGCP.Api.Controllers;

/// <summary>Papelera: los registros eliminados que se conservan por su historial. Solo con permiso para eliminar registros.</summary>
[ApiController, Route("api/v1/papelera"), Authorize(Policy = "registros.eliminar")]
public class PapeleraController(ServicioPapelera servicio) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Listar(string? tipo, string? busqueda, int pagina = 1, int tamanoPagina = 20) =>
        Ok(await servicio.Listar(tipo, busqueda, pagina, tamanoPagina));

    [HttpGet("tipos")]
    public IActionResult Tipos() => Ok(ServicioPapelera.TiposDisponibles());

    [HttpPost("{tipo}/{id:guid}/restaurar")]
    public async Task<IActionResult> Restaurar(string tipo, Guid id, string? motivo) => Ok(await servicio.Restaurar(tipo, id, motivo));
}
