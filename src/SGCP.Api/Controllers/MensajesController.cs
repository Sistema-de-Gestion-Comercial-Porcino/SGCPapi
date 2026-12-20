using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SGCP.Api.Contratos.Peticiones;
using SGCP.Api.Contratos.Respuestas;
using SGCP.Api.Servicios;

namespace SGCP.Api.Controllers;

/// <summary>
/// Sprint 6 · Mensajes de WhatsApp: las plantillas que el negocio puede cambiar, «Por avisar» (a quién le falta un mensaje) y
/// el registro de lo enviado. Hoy el mensaje lo envía la persona desde su WhatsApp con el enlace; el registro sirve igual
/// para un envío automático.
/// </summary>
[ApiController, Route("api/v1/mensajes"), Authorize, Produces("application/json")]
[ProducesResponseType(typeof(ErrorRespuesta), StatusCodes.Status401Unauthorized)]
[ProducesResponseType(typeof(ErrorRespuesta), StatusCodes.Status403Forbidden)]
public class MensajesController(ServicioPlantillas plantillas, ServicioMensajes mensajes) : ControllerBase
{
    /// <summary>Las plantillas, con su texto vigente, el de fábrica, las variables que admiten y una vista previa. Todo el personal
    /// las lee (el repartidor arma el aviso del pedido con ellas); el comprador no.</summary>
    [HttpGet("plantillas")]
    [ProducesResponseType(typeof(IReadOnlyList<PlantillaRespuesta>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Plantillas() => Ok(await plantillas.Listar());

    /// <summary>Cambia el texto de una plantilla.</summary>
    /// <response code="400">TEXTO_INVALIDO, VARIABLE_DESCONOCIDA o VARIABLE_REQUERIDA.</response>
    /// <response code="404">PLANTILLA_INVALIDA.</response>
    [HttpPut("plantillas/{clave}"), Authorize(Policy = "clientes.administrar")]
    [ProducesResponseType(typeof(PlantillaRespuesta), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErrorRespuesta), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ErrorRespuesta), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Guardar(string clave, PlantillaPeticion p) => Ok(await plantillas.Guardar(clave, p.Texto));

    /// <summary>Vuelve la plantilla a su texto de fábrica.</summary>
    [HttpDelete("plantillas/{clave}"), Authorize(Policy = "clientes.administrar")]
    [ProducesResponseType(typeof(PlantillaRespuesta), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErrorRespuesta), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Restaurar(string clave) => Ok(await plantillas.Restaurar(clave));

    /// <summary>A quién le falta un mensaje: cobros vencidos, pedidos listos o en camino, productos que volvieron y descuentos
    /// de clientes fidelizados, con el texto y el enlace de WhatsApp listos.</summary>
    [HttpGet("pendientes"), Authorize(Policy = "clientes.consultar")]
    [ProducesResponseType(typeof(IReadOnlyList<PendienteMensaje>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Pendientes() => Ok(await mensajes.Pendientes());

    /// <summary>Registra que se envió un mensaje (o que se quitó de «Por avisar» sin enviar). Avisar que volvió un producto marca
    /// el aviso como avisado. El mismo registro dentro de dos minutos no se repite.</summary>
    [HttpPost("enviados")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErrorRespuesta), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Registrar(MensajeEnviadoPeticion p)
    {
        var m = await mensajes.Registrar(p);
        return Ok(new { m.Id, m.Clave, m.Referencia, m.Canal, m.EnviadoEn });
    }
}

/// <summary>Sprint 6 · «Cómo va tu negocio». Lo ve quien consulta saldos (dueño, finanzas y ventas).</summary>
[ApiController, Route("api/v1/negocio"), Authorize(Policy = "saldos.consultar"), Produces("application/json")]
[ProducesResponseType(typeof(ErrorRespuesta), StatusCodes.Status401Unauthorized)]
[ProducesResponseType(typeof(ErrorRespuesta), StatusCodes.Status403Forbidden)]
public class NegocioController(ServicioNegocio servicio) : ControllerBase
{
    /// <summary>Los últimos 12 meses, lo más vendido y los mejores clientes de los últimos <paramref name="dias"/> días, lo que no
    /// se mueve hace 60 días y el resumen del <paramref name="mes"/> (yyyy-MM; por defecto, el mes en curso).</summary>
    /// <response code="400">MES_INVALIDO o DIAS_INVALIDOS.</response>
    [HttpGet]
    [ProducesResponseType(typeof(NegocioRespuesta), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErrorRespuesta), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Consultar(string? mes = null, int dias = 30, CancellationToken ct = default) => Ok(await servicio.Consultar(mes, dias, ct));
}
