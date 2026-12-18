using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SGCP.Api.Comun;
using SGCP.Api.Contratos.Peticiones;
using SGCP.Api.Contratos.Respuestas;
using SGCP.Api.Datos;
using SGCP.Api.Dominio.Entidades;
using SGCP.Api.Dominio.Enumeraciones;
using SGCP.Api.Servicios;

namespace SGCP.Api.Controllers;


[ApiController, Route("api/v1"), Authorize]
public class FinanzasController(SgcpContext db, ServicioFinanzas servicio) : ControllerBase
{
    [HttpGet("saldos"), Authorize(Policy = "saldos.consultar")]
    public async Task<IActionResult> Saldos(Guid? clienteId, Guid? pedidoId)
    {
        var cargos = await servicio.Saldos(clienteId, pedidoId);
        return Ok(new
        {
            Cargos = cargos,
            Total = cargos.Sum(x => x.Saldo),
            PorConcepto = cargos.GroupBy(x => new { x.Tipo, x.Condicion })
                .Select(g => new { g.Key.Tipo, g.Key.Condicion, Saldo = g.Sum(x => x.Saldo) })
        });
    }
    [HttpGet("cargos"), Authorize(Policy = "cargos.administrar")]
    public async Task<IActionResult> Cargos(Guid? pedidoId, Guid? id, int pagina = 1, int tamanoPagina = 20) =>
        Ok(await db.Cargos.AsNoTracking().Vigentes().Where(x => (pedidoId == null || x.PedidoId == pedidoId) && (id == null || x.Id == id))
            .OrderByDescending(x => x.Fecha).ThenBy(x => x.Id).Paginar(pagina, tamanoPagina));
    [HttpPost("cargos"), Authorize(Policy = "cargos.administrar")]
    public async Task<IActionResult> Cargo(CargoPeticion p) => StatusCode(201, new { Id = await servicio.CargoServicio(p) });
    [HttpPost("cargos/{id:guid}/anular"), Authorize(Policy = "cargos.administrar")]
    public async Task<IActionResult> AnularCargo(Guid id, MotivoPeticion p)
    {
        await servicio.AnularCargo(id, p.Motivo);
        return NoContent();
    }
    [HttpDelete("cargos/{id:guid}"), Authorize(Policy = "registros.eliminar")]
    public async Task<IActionResult> EliminarCargo(Guid id, string? motivo) => Ok(await servicio.EliminarCargo(id, motivo));
    /// <summary>H-04 · Resolución comercial de una entrega observada o de un pedido despachado (Ventas y Finanzas).</summary>
    [HttpPost("entregas/{id:guid}/resolucion"), Authorize(Policy = "cargos.administrar")]
    public async Task<IActionResult> ResolverEntrega(Guid id, ResolucionPeticion p)
    {
        await servicio.ResolverEntrega(id, p);
        return NoContent();
    }
    [HttpGet("pedidos/{id:guid}/condiciones-pago"), Authorize(Policy = "pagos.administrar")]
    public async Task<IActionResult> Condiciones(Guid id) => Ok(await db.CondicionesPago.AsNoTracking()
        .Where(x => x.PedidoId == id).OrderByDescending(x => x.FechaAcuerdo).ToListAsync());
    [HttpPost("pedidos/{id:guid}/condiciones-pago"), Authorize(Policy = "pagos.administrar")]
    public async Task<IActionResult> Condicion(Guid id, CondicionPeticion p) => StatusCode(201, new { Id = await servicio.Condicion(id, p) });
    /// <summary>Sprint 6 · Garantías del crédito (observación de la defensa: «para cobrar a crédito se debe dejar una garantía»).</summary>
    [HttpGet("garantias"), Authorize(Policy = "pagos.administrar")]
    public async Task<IActionResult> Garantias(Guid? pedidoId, Guid? clienteId, EstadoGarantia? estado) =>
        Ok(await (from g in db.Garantias.AsNoTracking()
                  join pe in db.Pedidos on g.PedidoId equals pe.Id
                  join c in db.Clientes on g.ClienteId equals c.Id
                  where (pedidoId == null || g.PedidoId == pedidoId) && (clienteId == null || g.ClienteId == clienteId)
                        && (estado == null || g.Estado == estado)
                  orderby g.Fecha descending
                  select new { g.Id, g.PedidoId, Pedido = pe.Codigo, g.ClienteId, Cliente = c.Nombre, g.Tipo, g.Importe, g.Descripcion,
                      g.Referencia, g.Fecha, g.Estado, g.CerradaEn, g.MotivoCierre, g.PagoId }).ToListAsync());
    [HttpPost("pedidos/{id:guid}/garantias"), Authorize(Policy = "pagos.administrar")]
    public async Task<IActionResult> Garantia(Guid id, GarantiaPeticion p) => StatusCode(201, new { Id = await servicio.RegistrarGarantia(id, p) });
    [HttpPost("garantias/{id:guid}/devolver"), Authorize(Policy = "pagos.administrar")]
    public async Task<IActionResult> DevolverGarantia(Guid id, MotivoPeticion p)
    {
        await servicio.DevolverGarantia(id, p.Motivo);
        return NoContent();
    }
    [HttpPost("garantias/{id:guid}/ejecutar"), Authorize(Policy = "pagos.administrar")]
    public async Task<IActionResult> EjecutarGarantia(Guid id, MotivoPeticion p) => Ok(new { Cobrado = await servicio.EjecutarGarantia(id, p.Motivo) });
    [HttpGet("pagos"), Authorize(Policy = "pagos.administrar")]
    public async Task<IActionResult> Pagos(Guid? clienteId, Guid? id, int pagina = 1, int tamanoPagina = 20) =>
        Ok(await db.Pagos.AsNoTracking().Vigentes().Where(x => (clienteId == null || x.ClienteId == clienteId) && (id == null || x.Id == id))
            // El pago de una seña eliminada sale de Cobranza junto con ella.
            .Where(x => !db.Senas.Any(sn => sn.PagoId == x.Id && sn.EliminadoEn != null))
            .OrderByDescending(x => x.Fecha).ThenBy(x => x.Id)
            .Select(x => new
            {
                x.Id, x.ClienteId, x.ReferenciaUnica, x.Comprobante, x.Importe, x.Fecha, x.Medio, x.Tipo, x.ResponsableId, x.Anulado, x.MotivoAnulacion,
                // H-09: una seña muestra en Cobranza el mismo estado que en su pantalla (RESUELTA, APLICADA o REGISTRADA, en ese orden).
                ImporteDevuelto = db.Senas.Where(s => s.PagoId == x.Id).Select(s => s.ImporteDevuelto).FirstOrDefault(),
                EstadoSena = x.Tipo != TipoPago.SENA ? null
                    : db.Senas.Any(s => s.PagoId == x.Id && s.ResueltaEn != null) ? "RESUELTA"
                    : db.Senas.Any(s => s.PagoId == x.Id && db.AplicacionesPago.Any(a => a.SenaId == s.Id)) ? "APLICADA" : "REGISTRADA"
            }).Paginar(pagina, tamanoPagina));
    [HttpPost("pagos"), Authorize(Policy = "pagos.administrar")]
    public async Task<IActionResult> Pago(PagoPeticion p)
    {
        var r = await servicio.Pago(p);
        return StatusCode(r.Repetido ? 200 : 201, r);
    }
    [HttpDelete("pagos/{id:guid}"), Authorize(Policy = "registros.eliminar")]
    public async Task<IActionResult> EliminarPago(Guid id, string? motivo) => Ok(await servicio.EliminarPago(id, motivo));
    [HttpPost("pagos/{id:guid}/anular"), Authorize(Policy = "pagos.administrar")]
    public async Task<IActionResult> AnularPago(Guid id, MotivoPeticion p)
    {
        await servicio.AnularPago(id, p.Motivo);
        return NoContent();
    }
    [HttpGet("senas"), Authorize(Policy = "pagos.administrar")]
    public async Task<IActionResult> Senas(Guid? pedidoId, int pagina = 1, int tamanoPagina = 20) =>
        Ok(await db.Senas.AsNoTracking().Vigentes().Where(x => pedidoId == null || x.PedidoId == pedidoId)
            .OrderBy(x => x.Id)
            .Select(x => new
            {
                x.Id, x.PagoId, x.PedidoId, x.AcuerdoResolucion, x.ResueltaEn,
                x.ImporteDevuelto, x.FechaDevolucion, x.MedioDevolucion, x.ReferenciaDevolucion,
                ResponsableDevolucion = db.Usuarios.Where(u => u.Id == x.ResponsableDevolucionId).Select(u => u.Nombre).FirstOrDefault(),
                // H-08: si ya se aplicó, a qué cargo; así la pantalla no ofrece «Aplicar» otra vez.
                AplicadaA = (from a in db.AplicacionesPago join c in db.Cargos on a.CargoId equals c.Id where a.SenaId == x.Id select c.Concepto).FirstOrDefault(),
                Estado = db.Pagos.Any(p => p.Id == x.PagoId && p.Anulado) ? "PAGO_ANULADO"
                    : x.ResueltaEn != null ? "RESUELTA"
                    : db.AplicacionesPago.Any(a => a.SenaId == x.Id) ? "APLICADA" : "REGISTRADA"
            }).Paginar(pagina, tamanoPagina));
    [HttpPost("senas"), Authorize(Policy = "pagos.administrar")]
    public async Task<IActionResult> Sena(SenaPeticion p)
    {
        var r = await servicio.Sena(p);
        return StatusCode(r.Repetido ? 200 : 201, r);
    }
    [HttpDelete("senas/{id:guid}"), Authorize(Policy = "registros.eliminar")]
    public async Task<IActionResult> EliminarSena(Guid id, string? motivo) => Ok(await servicio.EliminarSena(id, motivo));
    [HttpPost("senas/{id:guid}/aplicar"), Authorize(Policy = "pagos.administrar")]
    public async Task<IActionResult> Aplicar(Guid id, AplicarSenaPeticion p)
    {
        await servicio.AplicarSena(id, p.CargoId);
        return NoContent();
    }
    [HttpPost("senas/{id:guid}/resolver"), Authorize(Policy = "pagos.administrar")]
    public async Task<IActionResult> Resolver(Guid id, ResolucionSenaPeticion p)
    {
        await servicio.ResolverSena(id, p);
        return NoContent();
    }

    /// <summary>Sprint 6 · Créditos vencidos o por vencer (en <paramref name="dias"/> días) con el recordatorio de WhatsApp listo.</summary>
    /// <param name="dias">Días hacia adelante para incluir los créditos que están por vencer.</param>
    [HttpGet("recordatorios-cobro"), Authorize(Policy = "saldos.consultar")]
    public async Task<IActionResult> Recordatorios(int dias = 3) => Ok(await servicio.Recordatorios(dias));

    /// <summary>Lista seguimientos de cobro, filtrados por cliente y estado.</summary>
    /// <param name="clienteId">Cliente dueño del pedido de la condición.</param>
    /// <param name="estado">PENDIENTE, REALIZADO o CERRADO.</param>
    /// <param name="id">Un seguimiento en particular.</param>
    /// <param name="pagina">Página desde 1.</param>
    /// <param name="tamanoPagina">10, 20, 50 o 100.</param>
    [HttpGet("seguimientos-cobro"), Authorize(Policy = "saldos.consultar")]
    [ProducesResponseType(typeof(ErrorRespuesta), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Seguimientos(Guid? clienteId, EstadoSeguimiento? estado, Guid? id, int pagina = 1, int tamanoPagina = 20)
    {
        var q = db.SeguimientosCobro.AsNoTracking().Vigentes().Where(x => (estado == null || x.Estado == estado) && (id == null || x.Id == id));
        if (clienteId is not null)
            q = q.Where(x => db.CondicionesPago.Any(c => c.Id == x.CondicionPagoId
                && db.Pedidos.Any(p => p.Id == c.PedidoId && p.ClienteId == clienteId)));
        // Conserva los campos existentes y resuelve las etiquetas en una consulta paginada.
        var filas = from s in q
                    join c in db.CondicionesPago on s.CondicionPagoId equals c.Id
                    join p in db.Pedidos on c.PedidoId equals p.Id
                    join cliente in db.Clientes on p.ClienteId equals cliente.Id
                    orderby s.ProximaFecha, s.Id
                    select new { s.Id, s.CondicionPagoId, s.FechaGestion, s.Resultado, s.ProximaFecha, s.Estado,
                        PedidoId = p.Id, Pedido = p.Codigo, p.ClienteId, Cliente = cliente.Nombre, c.Vencimiento };
        return Ok(await filas.Paginar(pagina, tamanoPagina));
    }

    /// <summary>Elimina un seguimiento de cobro: sin gestiones se borra; cerrado va a la papelera.</summary>
    [HttpDelete("seguimientos-cobro/{id:guid}"), Authorize(Policy = "registros.eliminar")]
    public async Task<IActionResult> EliminarSeguimiento(Guid id, string? motivo) => Ok(await servicio.EliminarSeguimiento(id, motivo));

    /// <summary>Abre un seguimiento en PENDIENTE para una condición a crédito con saldo pendiente.</summary>
    /// <response code="201">Seguimiento creado.</response>
    /// <response code="400">La condición es de contado o el pedido no tiene saldo.</response>
    /// <response code="404">No existe la condición de pago.</response>
    [HttpPost("condiciones-pago/{id:guid}/seguimientos"), Authorize(Policy = "pagos.administrar")]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ErrorRespuesta), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ErrorRespuesta), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Seguimiento(Guid id, SeguimientoCobroPeticion p) =>
        StatusCode(201, new { Id = await servicio.CrearSeguimiento(id, p.ProximaFecha) });

    /// <summary>
    /// Registra una gestión. Pasa a REALIZADO y, si queda saldo, vuelve a PENDIENTE con la próxima fecha.
    /// Si el saldo llegó a cero, queda CERRADO.
    /// </summary>
    /// <response code="400">El seguimiento está cerrado, falta el resultado o, con saldo, la próxima fecha.</response>
    /// <response code="404">No existe el seguimiento.</response>
    [HttpPost("seguimientos-cobro/{id:guid}/gestion"), Authorize(Policy = "pagos.administrar")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErrorRespuesta), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ErrorRespuesta), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Gestion(Guid id, GestionCobroPeticion p) =>
        Ok(new { Id = id, Estado = await servicio.RegistrarGestion(id, p.Resultado, p.ProximaFecha) });

    /// <summary>Cierra el seguimiento cuando el pedido ya no tiene saldo. CERRADO no vuelve a modificarse.</summary>
    /// <response code="204">Seguimiento cerrado.</response>
    /// <response code="400">Sigue habiendo saldo o el seguimiento ya está cerrado.</response>
    /// <response code="404">No existe el seguimiento.</response>
    [HttpPost("seguimientos-cobro/{id:guid}/cerrar"), Authorize(Policy = "pagos.administrar")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ErrorRespuesta), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ErrorRespuesta), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> CerrarSeguimiento(Guid id)
    {
        await servicio.CerrarSeguimiento(id);
        return NoContent();
    }
}
