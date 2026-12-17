using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SGCP.Api.Comun;
using SGCP.Api.Contratos.Peticiones;
using SGCP.Api.Datos;
using SGCP.Api.Dominio.Entidades;
using SGCP.Api.Dominio.Enumeraciones;
using SGCP.Api.Seguridad;
using SGCP.Api.Servicios;

namespace SGCP.Api.Controllers;

[ApiController, Route("api/v1"), Authorize]
public class NotasVentaController(SgcpContext db, ActorActual actor, IConfiguration config, ServicioNotasVenta notas) : ControllerBase
{
    [HttpPost("pedidos/{pedidoId:guid}/nota-venta"), Authorize(Policy = "pagos.administrar")]
    public async Task<IActionResult> Emitir(Guid pedidoId) => StatusCode(201, await Respuesta(await notas.Emitir(pedidoId)));

    [HttpGet("pedidos/{pedidoId:guid}/nota-venta")]
    public async Task<IActionResult> PorPedido(Guid pedidoId)
    {
        var nota = await db.NotasVenta.AsNoTracking().Include(x => x.Lineas).Where(x => x.PedidoId == pedidoId && !x.Anulada)
            .OrderByDescending(x => x.Numero).FirstOrDefaultAsync();
        if (nota is null) throw new ReglaException("NOTA_NO_EMITIDA", "El pedido no tiene una nota de venta vigente.", 404);
        actor.VerDocumentoComercial(nota.ClienteId);
        return Ok(await Respuesta(nota.Id));
    }

    [HttpGet("notas-venta/{id:guid}")]
    public async Task<IActionResult> Ver(Guid id)
    {
        var nota = await db.NotasVenta.AsNoTracking().Include(x => x.Lineas).SingleOrDefaultAsync(x => x.Id == id)
            ?? throw new ReglaException("NO_ENCONTRADO", "Nota de venta no encontrada.", 404);
        actor.VerDocumentoComercial(nota.ClienteId);
        return Ok(await Respuesta(id));
    }

    [HttpGet("notas-venta")]
    public async Task<IActionResult> Listar(Guid? clienteId, DateOnly? desde, DateOnly? hasta, bool incluirAnuladas = false, int pagina = 1, int tamanoPagina = 20)
    {
        if (desde.HasValue && hasta.HasValue && desde > hasta)
            throw new ReglaException("FILTRO_INVALIDO", "El rango de fechas no es válido.", 400).ConDetalle("Desde", desde, "Debe ser anterior o igual a Hasta.");
        if (!actor.Comprador && !actor.Tiene("saldos.consultar"))
            throw new ReglaException("SIN_PERMISO", "No tienes permiso para esta operación.", 403);
        var q = db.NotasVenta.AsNoTracking().AsQueryable();
        if (actor.Comprador) q = q.Where(x => x.ClienteId == actor.ClienteId);
        if (clienteId.HasValue) q = q.Where(x => x.ClienteId == clienteId);
        if (!incluirAnuladas) q = q.Where(x => !x.Anulada);
        if (desde.HasValue) q = q.Where(x => x.Fecha >= HoraBolivia.InicioUtc(desde.Value));
        if (hasta.HasValue) q = q.Where(x => x.Fecha < HoraBolivia.InicioUtc(hasta.Value.AddDays(1)));
        var filas = q.OrderByDescending(x => x.Fecha).ThenByDescending(x => x.Numero)
            .Select(x => new { x.Id, x.Codigo, x.PedidoId, x.ClienteId, x.NombreCliente, x.Fecha, x.Total, x.Anulada, x.MotivoAnulacion });
        return Ok(await filas.Paginar(pagina, tamanoPagina));
    }

    [HttpPost("notas-venta/{id:guid}/anular"), Authorize(Policy = "pagos.administrar")]
    public async Task<IActionResult> Anular(Guid id, AnularNotaVentaPeticion p)
    {
        Validar.Motivo(p.Motivo, "Motivo");
        var nota = await db.NotasVenta.SingleOrDefaultAsync(x => x.Id == id)
            ?? throw new ReglaException("NO_ENCONTRADO", "Nota de venta no encontrada.", 404);
        if (nota.Anulada) throw new ReglaException("NOTA_ANULADA", "La nota ya está anulada.", 409);
        nota.Anulada = true; nota.MotivoAnulacion = p.Motivo!.Trim(); nota.AnuladaEn = DateTime.UtcNow; nota.AnuladaPorId = actor.Id;
        db.RegistrosAuditoria.Add(new RegistroAuditoria { Operacion = $"ANULAR_NOTA_VENTA {nota.Codigo}: {nota.MotivoAnulacion}", Entidad = "NotaVenta", EntidadId = nota.Id, Fecha = DateTime.UtcNow, UsuarioId = actor.Id });
        await db.SaveChangesAsync();
        return NoContent();
    }

    [HttpGet("notas-venta/{id:guid}/pdf")]
    public async Task<IActionResult> Pdf(Guid id)
    {
        var nota = await db.NotasVenta.AsNoTracking().Include(x => x.Lineas).SingleOrDefaultAsync(x => x.Id == id)
            ?? throw new ReglaException("NO_ENCONTRADO", "Nota de venta no encontrada.", 404);
        actor.VerDocumentoComercial(nota.ClienteId);
        var pedido = await db.Pedidos.AsNoTracking().SingleAsync(x => x.Id == nota.PedidoId);
        var entrega = await db.Entregas.AsNoTracking().Where(x => x.PedidoId == nota.PedidoId && x.Estado == EstadoEntrega.ENTREGADA)
            .OrderByDescending(x => x.FechaReal ?? x.ResueltaEn).FirstOrDefaultAsync();
        var pagado = await (from a in db.AplicacionesPago join p in db.Pagos on a.PagoId equals p.Id
                            join c in db.Cargos on a.CargoId equals c.Id
                            where c.PedidoId == nota.PedidoId && !p.Anulado && p.EliminadoEn == null
                            select a.Importe).SumAsync();
        var saldo = nota.Total - pagado;
        Response.Headers["Cache-Control"] = "no-store";
        return File(PdfNotaVenta.Crear(nota, pedido.Codigo, entrega?.FechaReal ?? entrega?.ResueltaEn, pagado, saldo, DatosNegocio.Desde(config)), "application/pdf", $"NotaVenta_{nota.Codigo}.pdf");
    }

    private async Task<object> Respuesta(Guid id)
    {
        var n = await db.NotasVenta.AsNoTracking().Include(x => x.Lineas).SingleAsync(x => x.Id == id);
        var pagado = await (from a in db.AplicacionesPago join p in db.Pagos on a.PagoId equals p.Id
                            join c in db.Cargos on a.CargoId equals c.Id
                            where c.PedidoId == n.PedidoId && !p.Anulado && p.EliminadoEn == null
                            select a.Importe).SumAsync();
        return new { n.Id, n.Numero, n.Codigo, n.PedidoId, n.ClienteId, n.NombreCliente, n.DocumentoCliente,
            n.DireccionCliente, n.Fecha, n.Total, ImporteEnLetras = ImporteEnLetras.Bolivianos(n.Total),
            Pagado = pagado, Saldo = n.Total - pagado, n.Anulada, n.MotivoAnulacion, n.AnuladaEn,
            Lineas = n.Lineas.OrderBy(x => x.Orden).Select(x => new { x.Id, x.Orden, x.Cantidad, x.Unidad, x.Concepto, x.PrecioUnitario, x.Subtotal }) };
    }
}
