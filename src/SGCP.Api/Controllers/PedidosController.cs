using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SGCP.Api.Comun;
using SGCP.Api.Contratos.Peticiones;
using SGCP.Api.Contratos.Respuestas;
using SGCP.Api.Datos;
using SGCP.Api.Dominio.Enumeraciones;
using SGCP.Api.Seguridad;
using SGCP.Api.Servicios;
namespace SGCP.Api.Controllers;

[ApiController, Route("api/v1/pedidos"), Authorize(Policy = "pedidos.consultar")]
[ProducesResponseType(typeof(ErrorRespuesta), StatusCodes.Status401Unauthorized)]
[ProducesResponseType(typeof(ErrorRespuesta), StatusCodes.Status403Forbidden)]
public class PedidosController(SgcpContext db, ServicioConfirmarPedido servicio, ActorActual actor) : ControllerBase
{
    /// <summary>Lista los pedidos visibles para la sesión con filtros y paginación.</summary>
    /// <param name="busqueda">Código de pedido o nombre del cliente.</param>
    /// <param name="estadoComercial">Estado comercial del pedido.</param>
    /// <param name="clienteId">Identificador del cliente.</param>
    /// <param name="estadoEntrega">Estado de la entrega del pedido (PREPARADA, DESPACHADA, OBSERVADA, ENTREGADA, CANCELADA).</param>
    /// <param name="ids">Identificadores separados por coma, para traer solo esos pedidos.</param>
    /// <param name="sinEntrega">Solo los pedidos que todavía no tienen entrega.</param>
    /// <param name="pagina">Número de página desde 1.</param>
    /// <param name="tamanoPagina">Cantidad por página. Admite 10, 20, 50 o 100.</param>
    /// <response code="400">Un filtro o la paginación no tiene un valor válido.</response>
    [HttpGet]
    [ProducesResponseType(typeof(ResultadoPaginado<object>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErrorRespuesta), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Listar(string? busqueda,
            EstadoComercial? estadoComercial,
            Guid? clienteId,
            EstadoEntrega? estadoEntrega,
            string? ids = null,
            bool? sinEntrega = null,
            int pagina = 1,
            int tamanoPagina = 20)
    {
        var q = db.Pedidos.AsNoTracking().Vigentes();
        // Para que una pantalla pida solo los pedidos que muestra (ids) o los que esperan entrega, sin traer el historial completo.
        if (Consultas.Ids(ids) is { } lista)
            q = q.Where(x => lista.Contains(x.Id));
        if (sinEntrega == true)
            q = q.Where(x => !db.Entregas.Any(e => e.PedidoId == x.Id && e.Estado != EstadoEntrega.CANCELADA && e.EliminadoEn == null));
        if (actor.Comprador)
            q = q.Where(x => x.ClienteId == actor.ClienteId);
        if (clienteId is not null)
            q = q.Where(x => x.ClienteId == clienteId);
        if (estadoComercial is not null)
            q = q.Where(x => x.EstadoComercial == estadoComercial);
        if (estadoEntrega is not null)
            q = q.Where(x => db.Entregas.Any(e => e.PedidoId == x.Id && e.Estado == estadoEntrega));
        if (!string.IsNullOrWhiteSpace(busqueda))
            q = q.Where(x => x.Codigo.Contains(busqueda) || x.Cliente.Nombre.Contains(busqueda));
        return Ok(await q.OrderByDescending(x => x.Fecha).ThenBy(x => x.Id).Select(x => new
        {
            x.Id,
            x.Codigo,
            x.Fecha,
            x.FechaComprometida,
            x.EstadoComercial,
            x.EstadoPreparacion,
            // H-05: estado de la entrega del pedido (PREPARADA, DESPACHADA, ENTREGADA, OBSERVADA, CANCELADA) o null si no tiene.
            EstadoEntrega = db.Entregas.Where(e => e.PedidoId == x.Id).Select(e => (EstadoEntrega?)e.Estado).FirstOrDefault(),
            x.ClienteId,
            Cliente = x.Cliente.Nombre
        }).Paginar(pagina, tamanoPagina));
    }
    /// <summary>Consulta el pedido, sus productos y su total. Los costos requieren permiso adicional.</summary>
    /// <param name="id">Identificador del pedido.</param>
    /// <response code="403">Falta permiso o el pedido pertenece a otro comprador.</response>
    /// <response code="404">El pedido no existe.</response>
    [HttpGet("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErrorRespuesta), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Ver(Guid id)
    {
        var p = await db.Pedidos.AsNoTracking()
            .Include(x => x.Cliente)
            .Include(x => x.Cotizacion)
            .Include(x => x.Detalles)
            .ThenInclude(x => x.Producto)
            .SingleOrDefaultAsync(x => x.Id == id) ?? throw new ReglaException("NO_ENCONTRADO", "Pedido no encontrado.", 404).ConDetalle("PedidoId", null, "Pedido seleccionado");
        actor.VerCliente(p.ClienteId);
        var costos = actor.Tiene("costos.consultar") && !actor.Comprador;
        var entrega = await db.Entregas.AsNoTracking().Where(e => e.PedidoId == id)
            .Select(e => new { e.Id, e.Estado, e.Version, e.ObservacionRecepcion, e.ResolucionComercial, e.ResueltaEn }).FirstOrDefaultAsync();
        // Sprint 6: cuánto de cada línea ya está reservado y cuánto falta producir.
        var detalleIds = p.Detalles.Select(x => x.Id).ToArray();
        var reservas = await db.Reservas.AsNoTracking()
            .Where(r => detalleIds.Contains(r.DetallePedidoId) && (r.Estado == EstadoReserva.ACTIVA || r.Estado == EstadoReserva.CONSUMIDA))
            .Select(r => new { r.DetallePedidoId, r.Cantidad }).ToListAsync();
        // Sprint 6: el margen resta los descuentos del pedido (fidelización, oferta, cupón o resolución comercial): antes un
        // pedido de Bs 120 con Bs 12,60 de oferta mostraba el margen como si se cobrara entero.
        var descuentos = -(await db.Cargos.AsNoTracking()
            .Where(c => c.PedidoId == id && c.Tipo == TipoCargo.AJUSTE && c.Importe < 0 && !c.Anulado && c.EliminadoEn == null)
            .Select(c => c.Importe).ToListAsync()).Sum();
        return Ok(new
        {
            p.Id,
            p.Codigo,
            p.Fecha,
            p.FechaComprometida,
            p.EstadoComercial,
            p.EstadoPreparacion,
            EstadoEntrega = entrega?.Estado,
            EntregaId = entrega?.Id,
            // H-04: lo necesario para resolver una entrega observada desde el pedido.
            VersionEntrega = entrega?.Version,
            ObservacionEntrega = entrega?.ObservacionRecepcion,
            ResolucionComercial = entrega?.ResolucionComercial,
            EntregaResueltaEn = entrega?.ResueltaEn,
            p.CondicionPago,
            p.ClienteId,
            Cliente = p.Cliente.Nombre,
            p.CotizacionId,
            Cotizacion = p.Cotizacion.Codigo,
            p.MotivoCancelacion,
            CostoEstimadoConfirmado = costos ? (decimal?)p.CostoEstimadoConfirmado : null,
            MargenEstimadoConfirmado = costos ? (decimal?)(p.MargenEstimadoConfirmado - descuentos) : null,
            Descuentos = descuentos,
            p.DescuentoFidelidad,
            p.DescuentoCupon,
            p.CodigoSeguimiento,
            Total = Consultas.Dinero(p.Detalles.Sum(x => x.CantidadConfirmada * x.PrecioAcordado)),
            Detalles = p.Detalles.Select(x => new
            {
                x.Id,
                x.ProductoId,
                Producto = x.Producto.Nombre,
                x.CantidadSolicitada,
                x.CantidadConfirmada,
                x.CantidadAcordada,
                Reservado = reservas.Where(r => r.DetallePedidoId == x.Id).Sum(r => r.Cantidad),
                Falta = x.Estado == EstadoDetalle.CANCELADO ? 0 : Math.Max(0, x.CantidadConfirmada - reservas.Where(r => r.DetallePedidoId == x.Id).Sum(r => r.Cantidad)),
                x.Unidad,
                x.PrecioAcordado,
                CostoReferenciaAcordado = costos ? (decimal?)x.CostoReferenciaAcordado : null,
                x.Estado,
                Subtotal = Consultas.Dinero(x.CantidadConfirmada * x.PrecioAcordado)
            })
        });
    }
    /// <summary>Confirma un pedido a partir de una cotización aceptada y vigente.</summary>
    /// <param name="p">Cotización, fecha comprometida y condición de pago.</param>
    /// <response code="201">Devuelve el identificador del pedido creado.</response>
    /// <response code="400">Datos inválidos, fecha o detalles incompletos.</response>
    /// <response code="404">La cotización no existe.</response>
    /// <response code="409">La cotización, el cliente o los productos no cumplen las condiciones de confirmación.</response>
    [HttpPost,
            Authorize(Policy = "pedidos.administrar")]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ErrorRespuesta), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ErrorRespuesta), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ErrorRespuesta), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Confirmar(PedidoPeticion p)
    {
        // Sprint 6: además del Id, qué se reservó solo y qué falta producir de cada línea.
        var r = await servicio.Confirmar(p);
        return StatusCode(201, new { r.Id, r.Codigo, Lineas = r.Lineas, r.DescuentoFidelidad, r.Descuento, r.CondicionRegistrada });
    }
    /// <summary>Sprint 6 · Ajusta un pedido confirmado antes de prepararlo, con acuerdo del cliente: cada línea baja a su nueva
    /// cantidad o sale del pedido (0). Libera y vuelve a reservar, y el cargo pasa a lo que se entrega.</summary>
    /// <response code="400">Cantidades inválidas, sin cambios, o el ajuste quitaría todo el pedido.</response>
    /// <response code="409">El pedido no está confirmado, ya tiene entrega o la línea tiene pagos por más de lo que quedaría.</response>
    [HttpPost("{id:guid}/ajustar"), Authorize(Policy = "pedidos.administrar")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErrorRespuesta), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ErrorRespuesta), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Ajustar(Guid id, AjustePedidoPeticion p) => Ok(await servicio.Ajustar(id, p));

    /// <summary>Sprint 6 · Con acuerdo del cliente, cada línea incompleta baja a lo ya reservado (las que no tienen nada salen),
    /// para entregar lo que hay sin esperar la producción.</summary>
    [HttpPost("{id:guid}/entregar-lo-reservado"), Authorize(Policy = "pedidos.administrar")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErrorRespuesta), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ErrorRespuesta), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> EntregarLoReservado(Guid id, MotivoPeticion p) => Ok(await servicio.EntregarLoReservado(id, p.Motivo));

    /// <summary>Cancela un pedido confirmado y registra el motivo.</summary>
    /// <param name="id">Identificador del pedido.</param>
    /// <param name="p">Motivo de la cancelación.</param>
    /// <response code="400">Falta el motivo o no es válido.</response>
    /// <response code="404">El pedido no existe.</response>
    /// <response code="409">El estado, el despacho o una seña pendiente de acuerdo impiden cancelar el pedido.</response>
    [HttpPost("{id:guid}/cancelar"),
            Authorize(Policy = "pedidos.administrar")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ErrorRespuesta), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ErrorRespuesta), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ErrorRespuesta), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Cancelar(Guid id,
            MotivoPeticion p)
    {
        await servicio.Cancelar(id, p.Motivo);
        return NoContent();
    }
    /// <summary>Elimina un pedido cancelado o cerrado (va a la papelera). Uno abierto responde PEDIDO_ABIERTO.</summary>
    /// <param name="id">Identificador del pedido.</param>
    /// <param name="motivo">Motivo de la eliminación (obligatorio).</param>
    [HttpDelete("{id:guid}"), Authorize(Policy = "registros.eliminar")]
    [ProducesResponseType(typeof(EliminacionRespuesta), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErrorRespuesta), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Eliminar(Guid id, string? motivo) => Ok(await servicio.Eliminar(id, motivo));
}
