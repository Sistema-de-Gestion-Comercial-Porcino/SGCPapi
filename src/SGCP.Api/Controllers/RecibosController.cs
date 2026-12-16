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
public class RecibosController(SgcpContext db, ActorActual actor) : ControllerBase
{
    [HttpGet("pagos/{id:guid}/recibo")]
    [Authorize(Policy = "saldos.consultar")]
    public async Task<IActionResult> Consultar(Guid id)
    {
        var pago = await db.Pagos.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id)
            ?? throw new ReglaException("NO_ENCONTRADO", "Pago no encontrado.", 404);
        if (pago.EliminadoEn is not null) throw new ReglaException("REGISTRO_ELIMINADO", "El pago está en la papelera.", 409);
        actor.VerCliente(pago.ClienteId);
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
        var saldo = await db.Cargos.AsNoTracking().Where(x => x.PedidoId != Guid.Empty).SumAsync(x => (decimal?)x.Importe) ?? 0m;
        var pagado = await db.AplicacionesPago.AsNoTracking().SumAsync(x => (decimal?)x.Importe) ?? 0m;
        var r = new ReciboRespuesta(pago.Id, pago.ReferenciaUnica, pago.Fecha, pago.Medio, pago.Importe,
            ImporteEnLetras.Bolivianos(pago.Importe), pago.Tipo == TipoPago.SENA ? "SENA" : "PAGO",
            cliente.Nombre, cliente.IdentificacionFiscal, pago.ResponsableId, pago.Anulado, pago.MotivoAnulacion,
            aplicaciones, saldo - pagado, sena?.PedidoId, sena?.ImporteDevuelto, sena?.FechaDevolucion,
            sena?.MedioDevolucion, sena?.ReferenciaDevolucion);
        return Ok(r);
    }

    [HttpGet("pagos/{id:guid}/recibo/pdf")]
    [Authorize(Policy = "saldos.consultar")]
    public async Task<IActionResult> Pdf(Guid id)
    {
        var consulta = await Consultar(id);
        if (consulta is not OkObjectResult ok || ok.Value is not ReciboRespuesta r)
            return consulta;
        Response.Headers["Cache-Control"] = "no-store";
        return File(PdfRecibo.Crear(r), "application/pdf", $"Recibo_{r.Referencia}.pdf");
    }
}
