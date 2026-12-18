using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SGCP.Api.Comun;
using SGCP.Api.Contratos.Respuestas;
using SGCP.Api.Datos;
using SGCP.Api.Dominio.Enumeraciones;
using SGCP.Api.Seguridad;
using SGCP.Api.Servicios;

namespace SGCP.Api.Controllers;

[ApiController, Route("api/v1"), Authorize]
public class RecibosController(SgcpContext db, ActorActual actor, ServicioFinanzas finanzas) : ControllerBase
{
    [HttpGet("pagos/{id:guid}/recibo")]
    public async Task<IActionResult> Consultar(Guid id)
    {
        var pago = await db.Pagos.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id)
            ?? throw new ReglaException("NO_ENCONTRADO", "Pago no encontrado.", 404);
        actor.VerDocumentoComercial(pago.ClienteId);
        if (pago.EliminadoEn is not null) throw new ReglaException("REGISTRO_ELIMINADO", "El pago está en la papelera.", 409);
        var cliente = await db.Clientes.AsNoTracking().SingleAsync(x => x.Id == pago.ClienteId);
        var apps = await db.AplicacionesPago.AsNoTracking().Where(x => x.PagoId == id).ToListAsync();
        var aplicaciones = new List<AplicacionReciboRespuesta>();
        foreach (var app in apps)
        {
            var cargo = await db.Cargos.AsNoTracking().SingleOrDefaultAsync(x => x.Id == app.CargoId);
            if (cargo is null) continue;
            var pedido = await db.Pedidos.AsNoTracking().SingleAsync(x => x.Id == cargo.PedidoId);
            aplicaciones.Add(new(cargo.PedidoId, pedido.Codigo, cargo.Concepto, app.Importe));
        }
        var sena = await db.Senas.AsNoTracking().SingleOrDefaultAsync(x => x.PagoId == id);
        // Saldo de este cliente solamente, con la misma regla de Cobranza (saldos?clienteId=):
        // cargos no anulados menos lo aplicado por pagos no anulados.
        var saldo = (await finanzas.Saldos(pago.ClienteId)).Sum(x => x.Saldo);
        var pedidoSena = sena is null ? null : await db.Pedidos.AsNoTracking().Where(x => x.Id == sena.PedidoId).Select(x => x.Codigo).SingleOrDefaultAsync();
        var r = new ReciboRespuesta(pago.Id, pago.ReferenciaUnica, pago.Fecha, pago.Medio, pago.Importe,
            ImporteEnLetras.Bolivianos(pago.Importe), pago.Tipo == TipoPago.SENA ? "SENA" : "PAGO",
            cliente.Nombre, cliente.IdentificacionFiscal, pago.ResponsableId, pago.Anulado, pago.MotivoAnulacion,
            aplicaciones, saldo, sena?.PedidoId, sena?.ImporteDevuelto, sena?.FechaDevolucion,
            sena?.MedioDevolucion, sena?.ReferenciaDevolucion, pedidoSena,
            string.IsNullOrWhiteSpace(pago.Comprobante) ? null : pago.Comprobante);
        return Ok(r);
    }

    [HttpGet("pagos/{id:guid}/recibo/pdf")]
    public async Task<IActionResult> Pdf(Guid id)
    {
        var consulta = await Consultar(id);
        if (consulta is not OkObjectResult ok || ok.Value is not ReciboRespuesta r)
            return consulta;
        Response.Headers["Cache-Control"] = "no-store";
        return File(PdfRecibo.Crear(r), "application/pdf", $"Recibo_{r.Referencia}.pdf");
    }
}
