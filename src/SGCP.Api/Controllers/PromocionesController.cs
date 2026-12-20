using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using SGCP.Api.Contratos.Peticiones;
using SGCP.Api.Contratos.Respuestas;
using SGCP.Api.Dominio.Enumeraciones;
using SGCP.Api.Servicios;

namespace SGCP.Api.Controllers;

/// <summary>
/// Sprint 6 · Ofertas y cupones. Las ve quien consulta costos (Ventas) y las cambia quien administra costos, como la regla de
/// fidelización. Un pedido lleva un solo descuento: al confirmarlo se aplica el mayor entre fidelización, ofertas y cupón.
/// </summary>
[ApiController, Route("api/v1/promociones"), Authorize, Produces("application/json")]
[ProducesResponseType(typeof(ErrorRespuesta), StatusCodes.Status401Unauthorized)]
[ProducesResponseType(typeof(ErrorRespuesta), StatusCodes.Status403Forbidden)]
public class PromocionesController(ServicioPromociones servicio) : ControllerBase
{
    /// <summary>Ofertas y cupones; con <paramref name="vigentes"/>, solo las activas que no terminaron.</summary>
    [HttpGet, Authorize(Policy = "costos.consultar")]
    [ProducesResponseType(typeof(IReadOnlyList<PromocionRespuesta>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Listar(bool vigentes = false) => Ok(await servicio.Listar(vigentes));

    /// <summary>Crea una oferta (producto, porcentaje y fechas) o un cupón (código, porcentaje, fechas y tope de usos).</summary>
    /// <response code="400">Fechas, porcentaje, código o producto inválidos.</response>
    /// <response code="409">CODIGO_REPETIDO.</response>
    [HttpPost, Authorize(Policy = "costos.administrar")]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ErrorRespuesta), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ErrorRespuesta), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Crear(PromocionPeticion p) => StatusCode(201, new { Id = await servicio.Guardar(null, p) });

    [HttpPut("{id:guid}"), Authorize(Policy = "costos.administrar")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ErrorRespuesta), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ErrorRespuesta), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Editar(Guid id, PromocionPeticion p)
    {
        await servicio.Guardar(id, p);
        return NoContent();
    }

    /// <summary>Activa o pausa una promoción; los pedidos ya confirmados conservan su descuento.</summary>
    [HttpPost("{id:guid}/estado"), Authorize(Policy = "costos.administrar")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Estado(Guid id, EstadoPromocionPeticion p)
    {
        await servicio.CambiarEstado(id, p.Activa);
        return NoContent();
    }

    /// <summary>
    /// Revisa un cupón antes de pedir: si vale hoy, su nombre, porcentaje y hasta cuándo. Para cualquier sesión, con el límite
    /// de intentos del inicio de sesión (no sirve para adivinar códigos).
    /// </summary>
    /// <response code="404">El cupón no existe, venció o se agotó.</response>
    [HttpGet("cupon/{codigo}"), EnableRateLimiting("acceso")]
    [ProducesResponseType(typeof(CuponValido), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErrorRespuesta), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Cupon(string codigo)
    {
        var c = await servicio.BuscarCupon(codigo);
        return c is null
            ? NotFound(new ErrorRespuesta("CUPON_INVALIDO", $"El cupón «{ServicioPromociones.NormalizarCodigo(codigo)}» no existe, ya venció o se agotó.", []))
            : Ok(new CuponValido(c.Codigo!, c.Nombre, c.Porcentaje, c.Hasta));
    }
}

/// <summary>Sprint 6 · «Avísame cuando vuelva»: el comprador lo pide; Ventas ve la lista y marca a quién ya avisó.</summary>
[ApiController, Route("api/v1/avisos-disponibilidad"), Authorize, Produces("application/json")]
[ProducesResponseType(typeof(ErrorRespuesta), StatusCodes.Status401Unauthorized)]
[ProducesResponseType(typeof(ErrorRespuesta), StatusCodes.Status403Forbidden)]
public class AvisosDisponibilidadController(ServicioAtencionClientes servicio) : ControllerBase
{
    /// <summary>El comprador pide que le avisen; si ya lo pidió, devuelve el mismo aviso.</summary>
    [HttpPost, Authorize(Roles = "COMPRADOR")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> Pedir(AvisoDisponibilidadPeticion p) => Ok(new { Id = await servicio.PedirAviso(p.ProductoId) });

    /// <summary>Los avisos del comprador que no canceló.</summary>
    [HttpGet("mios"), Authorize(Roles = "COMPRADOR")]
    [ProducesResponseType(typeof(IReadOnlyList<AvisoRespuesta>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Mios() => Ok(await servicio.Avisos(false, true));

    [HttpDelete("{id:guid}"), Authorize(Roles = "COMPRADOR")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Cancelar(Guid id)
    {
        await servicio.CancelarAviso(id);
        return NoContent();
    }

    /// <summary>Lo que esperan los clientes; los productos que ya volvieron, primero (listos para avisar).</summary>
    [HttpGet, Authorize(Policy = "clientes.consultar")]
    [ProducesResponseType(typeof(IReadOnlyList<AvisoRespuesta>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Listar(bool pendientes = true) => Ok(await servicio.Avisos(pendientes, false));

    /// <summary>Ya se le avisó al cliente (por WhatsApp o llamada).</summary>
    [HttpPost("{id:guid}/avisado"), Authorize(Policy = "clientes.administrar")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Avisado(Guid id)
    {
        await servicio.MarcarAvisado(id);
        return NoContent();
    }
}

/// <summary>Sprint 6 · Solicitudes de atención del comprador: una duda, un pedido grande o un reclamo.</summary>
[ApiController, Route("api/v1/atenciones"), Authorize, Produces("application/json")]
[ProducesResponseType(typeof(ErrorRespuesta), StatusCodes.Status401Unauthorized)]
[ProducesResponseType(typeof(ErrorRespuesta), StatusCodes.Status403Forbidden)]
public class AtencionesController(ServicioAtencionClientes servicio) : ControllerBase
{
    /// <summary>El comprador pide que lo atiendan (hasta 5 pendientes).</summary>
    [HttpPost, Authorize(Roles = "COMPRADOR")]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ErrorRespuesta), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Solicitar(SolicitudAtencionPeticion p) => StatusCode(201, new { Id = await servicio.SolicitarAtencion(p) });

    /// <summary>Las solicitudes del comprador, con la respuesta cuando ya se atendieron.</summary>
    [HttpGet("mias"), Authorize(Roles = "COMPRADOR")]
    [ProducesResponseType(typeof(IReadOnlyList<AtencionRespuesta>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Mias() => Ok(await servicio.Atenciones(null, true));

    [HttpGet, Authorize(Policy = "clientes.consultar")]
    [ProducesResponseType(typeof(IReadOnlyList<AtencionRespuesta>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Listar(EstadoAtencion? estado) => Ok(await servicio.Atenciones(estado, false));

    /// <summary>Marca la solicitud como atendida, con lo que se hizo o se respondió.</summary>
    [HttpPost("{id:guid}/atender"), Authorize(Policy = "clientes.administrar")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ErrorRespuesta), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Atender(Guid id, AtenderPeticion p)
    {
        await servicio.Atender(id, p);
        return NoContent();
    }
}
