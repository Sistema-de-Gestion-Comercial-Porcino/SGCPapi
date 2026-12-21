using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SGCP.Api.Contratos.Peticiones;
using SGCP.Api.Servicios;
namespace SGCP.Api.Controllers;

/// <summary>Sprint 6 · «Mi cuenta»: sesiones abiertas, contraseña, preferencias del comprador y eliminar la cuenta.</summary>
[ApiController, Route("api/v1/mi-cuenta"), Authorize]
public class MiCuentaController(ServicioCuenta servicio) : ControllerBase
{
    /// <summary>Datos de la cuenta y sesiones abiertas (la actual marcada).</summary>
    [HttpGet]
    public async Task<ActionResult<CuentaRespuesta>> Ver() => Ok(await servicio.Consultar());

    /// <summary>Cierra las demás sesiones; con <c>incluirActual=true</c>, también esta.</summary>
    [HttpPost("cerrar-sesiones")]
    public async Task<ActionResult<SesionesCerradas>> CerrarSesiones(bool incluirActual = false) => Ok(await servicio.CerrarSesiones(incluirActual));

    /// <summary>Cierra una sesión concreta de la lista.</summary>
    [HttpDelete("sesiones/{id:guid}")]
    public async Task<ActionResult<SesionesCerradas>> CerrarSesion(Guid id) => Ok(await servicio.CerrarSesiones(false, id));

    /// <summary>Cambia la contraseña con la actual; cierra las demás sesiones.</summary>
    [HttpPut("clave")]
    public async Task<ActionResult<SesionesCerradas>> CambiarClave(CambiarClavePeticion p) => Ok(await servicio.CambiarClave(p));

    /// <summary>El comprador acepta o deja de recibir ofertas por WhatsApp.</summary>
    [HttpPut("preferencias")]
    public async Task<ActionResult<CuentaRespuesta>> Preferencias(PreferenciasCuentaPeticion p) => Ok(await servicio.Preferencias(p));

    /// <summary>El comprador elimina su cuenta (confirma con su contraseña). Las cuentas del personal responden 403.</summary>
    [HttpPost("eliminar")]
    public async Task<ActionResult<CuentaEliminada>> Eliminar(EliminarCuentaPeticion p) => Ok(await servicio.Eliminar(p));
}
