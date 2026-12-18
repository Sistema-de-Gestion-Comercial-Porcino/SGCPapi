using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SGCP.Api.Contratos.Peticiones;
using SGCP.Api.Servicios;

namespace SGCP.Api.Controllers;

/// <summary>Sprint 6 · Venta directa: cotización, aceptación, pedido, reserva, garantía, pago y condición en un solo paso.</summary>
[ApiController, Route("api/v1/ventas-rapidas"), Authorize(Policy = "pedidos.administrar")]
public class VentasRapidasController(ServicioVentaRapida servicio) : ControllerBase
{
    /// <response code="201">El pedido quedó confirmado, con lo que se reservó y lo que falta producir.</response>
    /// <response code="409">Sin precio vigente, sin garantía suficiente para el crédito, cliente con deuda vencida...: no se registra nada.</response>
    [HttpPost]
    public async Task<IActionResult> Vender(VentaRapidaPeticion p) => StatusCode(201, await servicio.Vender(p));
}
