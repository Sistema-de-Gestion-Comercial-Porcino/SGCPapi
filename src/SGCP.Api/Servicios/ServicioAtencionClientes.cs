using Microsoft.EntityFrameworkCore;
using SGCP.Api.Comun;
using SGCP.Api.Contratos.Peticiones;
using SGCP.Api.Datos;
using SGCP.Api.Dominio.Entidades;
using SGCP.Api.Dominio.Enumeraciones;
using SGCP.Api.Seguridad;

namespace SGCP.Api.Servicios;

public record AvisoRespuesta(Guid Id, Guid ProductoId, string Producto, string Unidad, Guid ClienteId, string Cliente, string Telefono,
    DateTime CreadoEn, DateTime? AvisadoEn, bool Cancelado, bool DisponibleAhora);
public record AtencionRespuesta(Guid Id, Guid ClienteId, string Cliente, string Telefono, string Tema, string Mensaje, bool PrefiereLlamada,
    EstadoAtencion Estado, DateTime CreadaEn, DateTime? AtendidaEn, string? AtendidaPor, string Respuesta);

/// <summary>
/// Sprint 6 · Lo que el comprador pide desde la tienda o su cuenta, aparte de los pedidos: «Avísame cuando vuelva» y
/// solicitudes de atención. Ventas los ve en su lista, escribe al cliente y los marca como avisados o atendidos.
/// </summary>
public class ServicioAtencionClientes(SgcpContext db, UnidadTrabajo unidad, ActorActual actor, ServicioAuditoria auditoria, TimeProvider reloj)
{
    public static readonly string[] Temas = ["CONSULTA", "PEDIDO_GRANDE", "RECLAMO", "OTRO"];
    private DateTime Ahora => reloj.GetUtcNow().UtcDateTime;

    private async Task<Guid> ClienteDelComprador()
    {
        if (!actor.Comprador || actor.ClienteId is not Guid cliente)
            throw new ReglaException("COMPRADOR_REQUERIDO", "Inicia sesión con una cuenta de comprador vinculada a un cliente.", 403);
        if (!await db.Clientes.AnyAsync(x => x.Id == cliente && x.Activo))
            throw new ReglaException("CLIENTE_NO_ACTIVO", "Tu ficha de cliente está inactiva; contacta a Ventas.", 400);
        return cliente;
    }

    // ---------- Avísame cuando vuelva ----------

    /// <summary>Pide el aviso. Si ya lo pidió y sigue esperando, devuelve el mismo.</summary>
    public Task<Guid> PedirAviso(Guid productoId) => unidad.Ejecutar(async () =>
    {
        var cliente = await ClienteDelComprador();
        if (!await db.Productos.AnyAsync(x => x.Id == productoId && x.Activo && x.EliminadoEn == null))
            throw ReglaException.EnCampo("PRODUCTO_NO_ACTIVO", "Ese producto ya no está en el catálogo.", "ProductoId", productoId, 404);
        var existente = await db.AvisosDisponibilidad.Where(x => x.ClienteId == cliente && x.ProductoId == productoId && x.AvisadoEn == null && !x.Cancelado)
            .Select(x => (Guid?)x.Id).FirstOrDefaultAsync();
        if (existente is Guid id)
            return id;
        var aviso = new AvisoDisponibilidad { ProductoId = productoId, ClienteId = cliente, CreadoEn = Ahora };
        db.AvisosDisponibilidad.Add(aviso);
        auditoria.Registrar("PEDIR_AVISO", "Producto", productoId);
        return aviso.Id;
    });

    public Task<bool> CancelarAviso(Guid id) => unidad.Ejecutar(async () =>
    {
        var cliente = await ClienteDelComprador();
        var aviso = await db.AvisosDisponibilidad.SingleOrDefaultAsync(x => x.Id == id && x.ClienteId == cliente)
            ?? throw new ReglaException("NO_ENCONTRADO", "Ese aviso no está en tu cuenta.", 404);
        aviso.Cancelado = true;
        auditoria.Registrar("CANCELAR_AVISO", "AvisoDisponibilidad", id);
        return true;
    });

    public Task<bool> MarcarAvisado(Guid id) => unidad.Ejecutar(async () =>
    {
        var aviso = await db.AvisosDisponibilidad.FindAsync(id) ?? throw new ReglaException("NO_ENCONTRADO", "Aviso no encontrado.", 404);
        if (aviso.Cancelado)
            throw new ReglaException("AVISO_CANCELADO", "El cliente ya no espera este producto.");
        if (aviso.AvisadoEn is null)
        {
            aviso.AvisadoEn = Ahora;
            aviso.AvisadoPorId = actor.Id;
            auditoria.Registrar("AVISAR_DISPONIBLE", "AvisoDisponibilidad", id);
        }
        return true;
    });

    /// <summary>
    /// Avisos que esperan (o del comprador, los suyos). Con <paramref name="pendientes"/>, solo los que esperan; los que ya se
    /// pueden avisar porque el producto volvió van primero.
    /// </summary>
    public async Task<IReadOnlyList<AvisoRespuesta>> Avisos(bool pendientes, bool propios)
    {
        var q = db.AvisosDisponibilidad.AsNoTracking();
        if (propios)
        {
            var cliente = await ClienteDelComprador();
            q = q.Where(x => x.ClienteId == cliente && !x.Cancelado);
        }
        if (pendientes)
            q = q.Where(x => x.AvisadoEn == null && !x.Cancelado);
        var filas = await q.OrderByDescending(x => x.CreadoEn).Take(300)
            .Select(x => new { x.Id, x.ProductoId, Producto = x.Producto.Nombre, x.Producto.UnidadVenta, x.ClienteId, Cliente = x.Cliente.Nombre,
                x.Cliente.Telefono, x.CreadoEn, x.AvisadoEn, x.Cancelado }).ToListAsync();
        var disponibles = await SGCP.Api.Controllers.Trazabilidad.Disponibles(db, filas.Select(x => x.ProductoId).Distinct().ToList(), Ahora);
        return filas.Select(x => new AvisoRespuesta(x.Id, x.ProductoId, x.Producto, x.UnidadVenta, x.ClienteId, x.Cliente, x.Telefono, x.CreadoEn,
                x.AvisadoEn, x.Cancelado, disponibles.GetValueOrDefault(x.ProductoId) > 0))
            .OrderByDescending(x => x.AvisadoEn is null && x.DisponibleAhora).ThenBy(x => x.AvisadoEn is not null).ThenBy(x => x.CreadoEn).ToList();
    }

    /// <summary>Cuántos avisos esperan y el producto ya volvió: el número que ve Ventas en el menú.</summary>
    public async Task<int> AvisosListos() => (await Avisos(true, false)).Count(x => x.DisponibleAhora);

    // ---------- Solicitudes de atención ----------

    public Task<Guid> SolicitarAtencion(SolicitudAtencionPeticion p) => unidad.Ejecutar(async () =>
    {
        var cliente = await ClienteDelComprador();
        var tema = (p.Tema ?? "").Trim().ToUpperInvariant();
        if (!Temas.Contains(tema))
            throw ReglaException.EnCampo("TEMA_INVALIDO", "Elige de qué se trata: consulta, pedido grande, reclamo u otro.", "Tema", p.Tema);
        var mensaje = (p.Mensaje ?? "").Trim();
        if (mensaje.Length is < 5 or > 500)
            throw ReglaException.EnCampo("MENSAJE_INVALIDO", "Cuéntanos en pocas palabras qué necesitas (de 5 a 500 letras).", "Mensaje");
        // Para que no se acumulen: hasta 5 pendientes por cliente.
        if (await db.SolicitudesAtencion.CountAsync(x => x.ClienteId == cliente && x.Estado == EstadoAtencion.PENDIENTE) >= 5)
            throw new ReglaException("DEMASIADAS_SOLICITUDES", "Ya tienes 5 solicitudes esperando; te escribiremos pronto.");
        var s = new SolicitudAtencion { ClienteId = cliente, Tema = tema, Mensaje = mensaje, PrefiereLlamada = p.PrefiereLlamada, CreadaEn = Ahora };
        db.SolicitudesAtencion.Add(s);
        auditoria.Registrar("SOLICITAR_ATENCION " + tema, "SolicitudAtencion", s.Id);
        return s.Id;
    });

    public Task<bool> Atender(Guid id, AtenderPeticion p) => unidad.Ejecutar(async () =>
    {
        var s = await db.SolicitudesAtencion.FindAsync(id) ?? throw new ReglaException("NO_ENCONTRADO", "Solicitud no encontrada.", 404);
        if (s.Estado == EstadoAtencion.ATENDIDA)
            throw new ReglaException("YA_ATENDIDA", "Esta solicitud ya se atendió.");
        var respuesta = (p.Respuesta ?? "").Trim();
        if (respuesta.Length < 3)
            throw ReglaException.EnCampo("RESPUESTA_REQUERIDA", "Anota qué se hizo o qué se le respondió.", "Respuesta");
        s.Estado = EstadoAtencion.ATENDIDA;
        s.AtendidaEn = Ahora;
        s.AtendidaPorId = actor.Id;
        s.Respuesta = respuesta;
        auditoria.Registrar("ATENDER", "SolicitudAtencion", id);
        return true;
    });

    public async Task<IReadOnlyList<AtencionRespuesta>> Atenciones(EstadoAtencion? estado, bool propias)
    {
        var q = db.SolicitudesAtencion.AsNoTracking();
        if (propias)
        {
            var cliente = await ClienteDelComprador();
            q = q.Where(x => x.ClienteId == cliente);
        }
        if (estado is not null)
            q = q.Where(x => x.Estado == estado);
        var filas = await q.OrderBy(x => x.Estado == EstadoAtencion.ATENDIDA).ThenByDescending(x => x.CreadaEn).Take(300)
            .Select(x => new { S = x, Cliente = x.Cliente.Nombre, x.Cliente.Telefono }).ToListAsync();
        var quienes = filas.Where(x => x.S.AtendidaPorId != null).Select(x => x.S.AtendidaPorId!.Value).Distinct().ToList();
        var nombres = await db.Usuarios.Where(x => quienes.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.Nombre);
        return filas.Select(x => new AtencionRespuesta(x.S.Id, x.S.ClienteId, x.Cliente, propias ? "" : x.Telefono, x.S.Tema, x.S.Mensaje, x.S.PrefiereLlamada,
            x.S.Estado, x.S.CreadaEn, x.S.AtendidaEn, propias ? null : x.S.AtendidaPorId is Guid u ? nombres.GetValueOrDefault(u) : null, x.S.Respuesta)).ToList();
    }

    public Task<int> AtencionesPendientes() => db.SolicitudesAtencion.CountAsync(x => x.Estado == EstadoAtencion.PENDIENTE);
}
