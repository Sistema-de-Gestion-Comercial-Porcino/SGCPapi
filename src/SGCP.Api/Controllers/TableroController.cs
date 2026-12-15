using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SGCP.Api.Contratos.Respuestas;
using SGCP.Api.Servicios;

namespace SGCP.Api.Controllers;

[ApiController, Route("api/v1/tablero"), Authorize]
public class TableroController(ServicioTablero tablero) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<TableroRespuesta>> Consultar(DateOnly? desde, DateOnly? hasta, CancellationToken cancelacion) =>
        Ok(await tablero.Consultar(desde, hasta, cancelacion));
}
