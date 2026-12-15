using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SGCP.Api.Comun;
using SGCP.Api.Datos;
using SGCP.Api.Seguridad;
using SGCP.Api.Servicios;

namespace SGCP.Api.Controllers;

[ApiController, Route("api/v1")]
[Authorize(Policy = "saldos.consultar")]
public class EstadoCuentaController(SgcpContext db, ServicioEstadoCuenta servicio, ActorActual actor) : ControllerBase
{
    [HttpGet("clientes/{id:guid}/estado-cuenta")]
    public async Task<IActionResult> Consultar(Guid id, DateOnly? desde, DateOnly? hasta)
    {
        var cliente = await db.Clientes.FindAsync(id)
            ?? throw new ReglaException("NO_ENCONTRADO", "Cliente no encontrado.", 404);
        if (cliente.EliminadoEn is not null) throw new ReglaException("REGISTRO_ELIMINADO", "El cliente está en la papelera.", 409);
        actor.VerCliente(id);
        var inicio = desde ?? new DateOnly(DateTime.UtcNow.Year, DateTime.UtcNow.Month, 1);
        var fin = hasta ?? DateOnly.FromDateTime(HoraBolivia.Dia(DateTime.UtcNow));
        if (inicio > fin) throw new ReglaException("FILTRO_INVALIDO", "El rango de fechas no es válido.", 400).ConDetalle("Desde", desde, "Debe ser anterior o igual a Hasta.");
        var movimientos = await servicio.Movimientos(id, inicio, fin);
        var saldo = movimientos.LastOrDefault()?.Saldo ?? 0m;
        return Ok(new { Cliente = cliente.Nombre, Desde = inicio, Hasta = fin, Movimientos = movimientos, Saldo = saldo });
    }

    [HttpGet("clientes/{id:guid}/estado-cuenta/pdf")]
    public async Task<IActionResult> Pdf(Guid id, DateOnly? desde, DateOnly? hasta)
    {
        var resultado = await Consultar(id, desde, hasta);
        if (resultado is not OkObjectResult ok) return resultado;
        Response.Headers["Cache-Control"] = "no-store";
        return File(PdfEstadoCuenta.Crear(ok.Value!), "application/pdf", "EstadoCuenta.pdf");
    }
}
