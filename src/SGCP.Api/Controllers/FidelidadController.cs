using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SGCP.Api.Contratos.Peticiones;
using SGCP.Api.Servicios;

namespace SGCP.Api.Controllers;

/// <summary>Sprint 6 · Descuento por fidelidad: la regla y qué clientes la cumplen.</summary>
[ApiController, Route("api/v1"), Authorize]
public class FidelidadController(ServicioFidelidad servicio) : ControllerBase
{
    [HttpGet("fidelidad"), Authorize(Policy = "clientes.consultar")]
    public async Task<IActionResult> Configuracion()
    {
        var c = await servicio.Configuracion();
        return Ok(new { c.Activa, c.MesesAntiguedad, c.PedidosMinimos, c.Porcentaje, c.ActualizadaEn });
    }

    [HttpPut("fidelidad"), Authorize(Policy = "costos.administrar")]
    public async Task<IActionResult> Configurar(FidelidadPeticion p)
    {
        var c = await servicio.Configurar(p);
        return Ok(new { c.Activa, c.MesesAntiguedad, c.PedidosMinimos, c.Porcentaje, c.ActualizadaEn });
    }

    /// <summary>Clientes activos con su antigüedad, pedidos y total comprado; los que tienen el descuento, primero.</summary>
    [HttpGet("clientes-fieles"), Authorize(Policy = "clientes.consultar")]
    public async Task<IActionResult> Clientes(Guid? clienteId, bool? soloElegibles) =>
        Ok((await servicio.Clientes(clienteId)).Where(x => soloElegibles != true || x.Elegible));
}
