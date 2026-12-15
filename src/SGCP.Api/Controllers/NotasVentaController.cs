using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SGCP.Api.Comun;
using SGCP.Api.Datos;
using SGCP.Api.Dominio.Entidades;
using SGCP.Api.Dominio.Enumeraciones;
using SGCP.Api.Seguridad;
using SGCP.Api.Servicios;

namespace SGCP.Api.Controllers;

[ApiController, Route("api/v1"), Authorize]
public class NotasVentaController(SgcpContext db, ActorActual actor) : ControllerBase
{
    [HttpPost("pedidos/{pedidoId:guid}/nota-venta"), Authorize(Policy = "pagos.administrar")]
    public async Task<IActionResult> Emitir(Guid pedidoId)
    {
        var pedido = await db.Pedidos.AsNoTracking().Vigentes().Include(x => x.Cliente)
            .SingleOrDefaultAsync(x => x.Id == pedidoId);
        if (pedido is null) throw new ReglaException("NO_ENCONTRADO", "Pedido no encontrado.", 404);
        if (pedido.EstadoComercial == EstadoComercial.CANCELADO)
            throw new ReglaException("PEDIDO_NO_VIGENTE", "El pedido está cancelado.", 409);
        var entrega = await db.Entregas.AsNoTracking().Vigentes()
            .Where(x => x.PedidoId == pedidoId).OrderByDescending(x => x.FechaReal).FirstOrDefaultAsync();
        if (entrega?.Estado != EstadoEntrega.ENTREGADA)
            throw new ReglaException("PEDIDO_NO_ENTREGADO", "La nota de venta se emite al entregar el pedido.", 409);
        if (await db.NotasVenta.AnyAsync(x => x.PedidoId == pedidoId && !x.Anulada))
            throw new ReglaException("NOTA_YA_EMITIDA", "El pedido ya tiene una nota de venta vigente.", 409);

        var cargos = await db.Cargos.AsNoTracking().Vigentes()
            .Where(x => x.PedidoId == pedidoId && !x.Anulado)
            .OrderBy(x => x.Tipo == TipoCargo.PRODUCTO ? 0 : x.Tipo == TipoCargo.SERVICIO ? 1 : 2)
            .ThenBy(x => x.Fecha).ThenBy(x => x.Id).ToListAsync();
        var lineas = new List<NotaVentaLinea>();
        foreach (var cargo in cargos)
        {
            var cantidad = 1m;
            var unidad = "servicio";
            var concepto = cargo.Concepto;
            var precio = cargo.Importe;
            if (cargo.Tipo == TipoCargo.PRODUCTO && cargo.DetallePedidoId is Guid detalleId)
            {
                var detalle = await db.DetallesPedido.AsNoTracking().Include(x => x.Producto)
                    .SingleOrDefaultAsync(x => x.Id == detalleId);
                if (detalle is not null) { cantidad = detalle.CantidadConfirmada; unidad = detalle.Unidad; concepto = detalle.Producto.Nombre; precio = detalle.PrecioAcordado; }
            }
            if (cargo.Tipo == TipoCargo.AJUSTE) { cantidad = 1m; unidad = "ajuste"; precio = cargo.Importe; }
            lineas.Add(new NotaVentaLinea { Orden = lineas.Count + 1, Cantidad = cantidad, Unidad = unidad,
                Concepto = concepto, PrecioUnitario = precio, Subtotal = cargo.Importe });
        }
        var total = lineas.Sum(x => x.Subtotal);
        if (total <= 0) throw new ReglaException("NOTA_SIN_IMPORTE", "La suma de los cargos vigentes debe ser mayor que cero.", 409);
        await using var tx = await db.Database.BeginTransactionAsync();
        var numero = await SiguienteNumero();
        var nota = new NotaVenta { Numero = numero, Codigo = $"NV-{numero:000000}", PedidoId = pedido.Id,
            ClienteId = pedido.ClienteId, NombreCliente = pedido.Cliente.Nombre,
            DocumentoCliente = pedido.Cliente.IdentificacionFiscal, DireccionCliente = pedido.Cliente.Direccion,
            Fecha = DateTime.UtcNow, Total = total, EmitidaPorId = actor.Id, Lineas = lineas };
        db.NotasVenta.Add(nota);
        db.RegistrosAuditoria.Add(new RegistroAuditoria { Operacion = "EMITIR_NOTA_VENTA", Entidad = "NotaVenta", EntidadId = nota.Id, Fecha = DateTime.UtcNow, UsuarioId = actor.Id });
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return StatusCode(201, await Respuesta(nota.Id));
    }

    private async Task<int> SiguienteNumero()
    {
        for (var intento = 0; intento < 3; intento++)
        {
            var siguiente = (await db.NotasVenta.Select(x => (int?)x.Numero).MaxAsync() ?? 0) + 1;
            if (!await db.NotasVenta.AnyAsync(x => x.Numero == siguiente)) return siguiente;
        }
        throw new ReglaException("NUMERO_NO_DISPONIBLE", "No fue posible reservar el número correlativo.", 409);
    }

    [HttpGet("pedidos/{pedidoId:guid}/nota-venta")]
    [Authorize(Policy = "saldos.consultar")]
    public async Task<IActionResult> PorPedido(Guid pedidoId)
    {
        var nota = await db.NotasVenta.AsNoTracking().Include(x => x.Lineas).Where(x => x.PedidoId == pedidoId && !x.Anulada)
            .OrderByDescending(x => x.Numero).FirstOrDefaultAsync();
        if (nota is null) throw new ReglaException("NOTA_NO_EMITIDA", "El pedido no tiene una nota de venta vigente.", 404);
        actor.VerCliente(nota.ClienteId);
        return Ok(await Respuesta(nota.Id));
    }

    [HttpGet("notas-venta/{id:guid}")]
    [Authorize(Policy = "saldos.consultar")]
    public async Task<IActionResult> Ver(Guid id)
    {
        var nota = await db.NotasVenta.AsNoTracking().Include(x => x.Lineas).SingleOrDefaultAsync(x => x.Id == id)
            ?? throw new ReglaException("NO_ENCONTRADO", "Nota de venta no encontrada.", 404);
        actor.VerCliente(nota.ClienteId);
        return Ok(await Respuesta(id));
    }

}
