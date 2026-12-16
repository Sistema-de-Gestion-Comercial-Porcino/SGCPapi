using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SGCP.Api.Comun;
using SGCP.Api.Datos;
using SGCP.Api.Seguridad;
using SGCP.Api.Servicios;

namespace SGCP.Api.Controllers;

[ApiController, Route("api/v1"), Authorize]
public class EstadoCuentaController(SgcpContext db, ServicioEstadoCuenta servicio, ActorActual actor, IConfiguration config) : ControllerBase
{
    [HttpGet("clientes/{id:guid}/estado-cuenta")]
    public async Task<IActionResult> Consultar(Guid id, DateOnly? desde, DateOnly? hasta)
    {
        actor.VerDocumentoComercial(id);
        var cliente = await db.Clientes.FindAsync(id)
            ?? throw new ReglaException("NO_ENCONTRADO", "Cliente no encontrado.", 404);
        if (cliente.EliminadoEn is not null) throw new ReglaException("REGISTRO_ELIMINADO", "El cliente está en la papelera.", 409);
        // Días de Bolivia; por defecto, el mes en curso.
        var hoy = HoraBolivia.Dia(DateTime.UtcNow);
        var inicio = desde ?? new DateOnly(hoy.Year, hoy.Month, 1);
        var fin = hasta ?? hoy;
        if (inicio > fin) throw new ReglaException("FILTRO_INVALIDO", "El rango de fechas no es válido.", 400).ConDetalle("Desde", desde, "Debe ser anterior o igual a Hasta.");
        return Ok(await servicio.Consultar(id, inicio, fin));
    }

    [HttpGet("clientes/{id:guid}/estado-cuenta/pdf")]
    public async Task<IActionResult> Pdf(Guid id, DateOnly? desde, DateOnly? hasta)
    {
        var resultado = await Consultar(id, desde, hasta);
        if (resultado is not OkObjectResult ok) return resultado;
        Response.Headers["Cache-Control"] = "no-store";
        var estado = (EstadoCuenta)ok.Value!;
        var negocio = DatosNegocio.Desde(config);
        return File(PdfEstadoCuenta.Crear(estado, negocio), "application/pdf", $"EstadoCuenta_{estado.Desde:yyyy-MM-dd}_{estado.Hasta:yyyy-MM-dd}.pdf");
    }
}
