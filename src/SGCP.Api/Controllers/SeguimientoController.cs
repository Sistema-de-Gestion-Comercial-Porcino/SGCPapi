using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using SGCP.Api.Comun;
using SGCP.Api.Contratos.Respuestas;
using SGCP.Api.Datos;
using SGCP.Api.Dominio.Enumeraciones;
namespace SGCP.Api.Controllers;

/// <summary>Un paso del seguimiento. <c>Estado</c>: HECHO, ACTUAL, PENDIENTE, AVISO (entrega observada) o CANCELADO.</summary>
public record PasoSeguimiento(string Clave, string Titulo, string Detalle, DateTime? Fecha, string Estado);
public record LineaSeguimiento(string Producto, decimal Cantidad, string Unidad);
/// <summary>Lo que ve el cliente con su código: el estado y los productos, sin precios, saldo, dirección ni teléfono.</summary>
public record SeguimientoRespuesta(string Pedido, string CodigoSeguimiento, string Cliente, string Estado, DateTime Confirmado,
    DateTime FechaComprometida, string? Modalidad, IReadOnlyList<PasoSeguimiento> Pasos, IReadOnlyList<LineaSeguimiento> Lineas);

/// <summary>
/// Sprint 6 · Seguimiento del pedido con un código, como el enlace de seguimiento de una tienda en línea: el cliente lo abre
/// sin iniciar sesión. El código es al azar (no el PED-… correlativo) y la consulta está limitada por IP.
/// </summary>
[ApiController, Route("api/v1/seguimiento"), AllowAnonymous, EnableRateLimiting("seguimiento"), Produces("application/json")]
public class SeguimientoController(SgcpContext db) : ControllerBase
{
    [HttpGet("{codigo}")]
    [ProducesResponseType(typeof(SeguimientoRespuesta), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErrorRespuesta), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<SeguimientoRespuesta>> Ver(string codigo)
    {
        var normalizado = CodigoSeguimiento.Normalizar(codigo);
        var p = !CodigoSeguimiento.Valido(normalizado) ? null : await db.Pedidos.AsNoTracking().Vigentes()
            .Include(x => x.Cliente).Include(x => x.Detalles).ThenInclude(x => x.Producto)
            .SingleOrDefaultAsync(x => x.CodigoSeguimiento == normalizado);
        if (p is null)
            throw new ReglaException("NO_ENCONTRADO", "No encontramos un pedido con ese código. Revisa que esté bien escrito.", 404);
        var entrega = await db.Entregas.AsNoTracking().Where(e => e.PedidoId == p.Id)
            .Select(e => new { e.Modalidad, e.Estado, e.PreparadaEn, e.DespachadaEn, e.FechaReal, e.FechaConfirmacion }).FirstOrDefaultAsync();
        var lineas = p.Detalles.Where(d => d.Estado != EstadoDetalle.CANCELADO).OrderBy(d => d.Producto.Nombre).ToList();
        var ids = lineas.Select(d => d.Id).ToArray();
        var reservado = (await db.Reservas.AsNoTracking()
                .Where(r => ids.Contains(r.DetallePedidoId) && (r.Estado == EstadoReserva.ACTIVA || r.Estado == EstadoReserva.CONSUMIDA))
                .Select(r => new { r.DetallePedidoId, r.Cantidad }).ToListAsync())
            .GroupBy(r => r.DetallePedidoId).ToDictionary(g => g.Key, g => g.Sum(r => r.Cantidad));
        var todoSeparado = lineas.All(d => reservado.GetValueOrDefault(d.Id) >= d.CantidadConfirmada);

        var pasos = Pasos(p.Fecha, p.EstadoComercial, todoSeparado, entrega?.Modalidad, entrega?.Estado, entrega?.PreparadaEn,
            entrega?.DespachadaEn, entrega?.FechaReal ?? entrega?.FechaConfirmacion);
        var actual = pasos.Last(x => x.Estado != "PENDIENTE");
        return new SeguimientoRespuesta(p.Codigo, p.CodigoSeguimiento!, p.Cliente.Nombre, actual.Titulo, p.Fecha, p.FechaComprometida,
            entrega?.Modalidad.ToString(), pasos, lineas.Select(d => new LineaSeguimiento(d.Producto.Nombre, d.CantidadConfirmada, d.Unidad)).ToList());
    }

    /// <summary>
    /// Confirmado → En preparación → Listo para recoger (o Preparado → En camino, si va a domicilio) → Entregado. El paso actual es
    /// el último alcanzado; antes de preparar no se sabe si irá a domicilio, así que «En camino» aparece cuando la entrega lo es.
    /// </summary>
    public static List<PasoSeguimiento> Pasos(DateTime confirmado, EstadoComercial estado, bool todoSeparado, ModalidadEntrega? modalidad,
        EstadoEntrega? entrega, DateTime? preparada, DateTime? despachada, DateTime? entregada)
    {
        if (estado == EstadoComercial.CANCELADO)
            return [new("CONFIRMADO", "Pedido confirmado", "Recibimos tu pedido.", confirmado, "HECHO"),
                new("CANCELADO", "Pedido cancelado", "Este pedido se canceló. Si tienes dudas, escríbenos.", null, "CANCELADO")];
        var domicilio = modalidad == ModalidadEntrega.DOMICILIO;
        var lista = entrega is not null and not EstadoEntrega.CANCELADA;
        var final = entrega is EstadoEntrega.ENTREGADA or EstadoEntrega.OBSERVADA;
        var hitos = new List<(PasoSeguimiento Paso, bool Alcanzado)>
        {
            (new("CONFIRMADO", "Pedido confirmado", "Recibimos tu pedido.", confirmado, ""), true),
            (new("PREPARACION", "En preparación", lista ? "Tu pedido se preparó y pesó."
                : todoSeparado ? "Tus productos ya están separados en cámara y los estamos alistando."
                : "Parte de tu pedido se está produciendo; lo alistamos en cuanto esté.", null, ""), true)
        };
        if (domicilio)
        {
            hitos.Add((new("PREPARADO", "Preparado", "Tu pedido está listo para salir a reparto.", preparada, ""), lista));
            hitos.Add((new("EN_CAMINO", "En camino", "El repartidor salió con tu pedido.", despachada, ""),
                entrega is EstadoEntrega.DESPACHADA || final));
        }
        else
            hitos.Add((new("LISTO", "Listo para recoger", "Puedes pasar a recogerlo por el local.", preparada, ""), lista));
        hitos.Add(entrega == EstadoEntrega.OBSERVADA
            ? (new("ENTREGADO", "Entrega con observación", "Hubo una diferencia al entregar y la estamos revisando contigo.", entregada, ""), true)
            : (new("ENTREGADO", "Entregado", final ? "¡Gracias por tu compra!" : domicilio ? "Te avisaremos cuando lo recibas." : "Te esperamos en el local.",
                final ? entregada : null, ""), final));
        var ultimo = hitos.FindLastIndex(x => x.Alcanzado);
        return hitos.Select((x, i) => x.Paso with
        {
            Estado = i > ultimo ? "PENDIENTE" : i < ultimo ? "HECHO" : entrega == EstadoEntrega.OBSERVADA ? "AVISO" : final ? "HECHO" : "ACTUAL",
            Fecha = i > ultimo ? null : x.Paso.Fecha
        }).ToList();
    }
}
