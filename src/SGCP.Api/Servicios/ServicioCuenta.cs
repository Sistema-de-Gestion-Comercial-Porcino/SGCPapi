using System.Security.Cryptography;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SGCP.Api.Comun;
using SGCP.Api.Contratos.Peticiones;
using SGCP.Api.Datos;
using SGCP.Api.Dominio.Entidades;
using SGCP.Api.Dominio.Enumeraciones;
using SGCP.Api.Seguridad;
namespace SGCP.Api.Servicios;

public record SesionCuenta(Guid Id, DateTime Inicio, DateTime Expira, string Dispositivo, bool Actual);
public record CuentaRespuesta(Guid Id, string Nombre, string Login, string Correo, string? Telefono, DateTime CreadoEn,
    DateTime? UltimoAcceso, bool Comprador, string? Cliente, bool RecibeOfertas, DateTime? RecibeOfertasDesde,
    List<SesionCuenta> Sesiones);
public record SesionesCerradas(int Cerradas, bool IncluyeActual);
public record CuentaEliminada(bool ClienteConservado, int SolicitudesCanceladas, string Mensaje);

/// <summary>
/// Sprint 6 · «Mi cuenta»: lo que cada persona hace con su propia cuenta. Cualquier usuario ve sus sesiones abiertas, las
/// cierra y cambia su contraseña; el comprador además decide si quiere recibir ofertas y puede eliminar su cuenta.
/// </summary>
public class ServicioCuenta(SgcpContext db, ActorActual actor, UnidadTrabajo unidad, ServicioAuditoria auditoria)
{
    /// <summary>Motivo con que queda en la papelera la ficha de un cliente que borró su cuenta: sus datos ya no existen.</summary>
    public const string MotivoClienteBorrado = "El cliente eliminó su cuenta del portal.";

    private readonly PasswordHasher<Usuario> hasher = new();

    private async Task<Usuario> Usuario() => await db.Usuarios.Include(x => x.Cliente).Include(x => x.Roles)
        .SingleOrDefaultAsync(x => x.Id == actor.Id && x.EliminadoEn == null)
        ?? throw new ReglaException("SESION_REQUERIDA", "Inicia sesión nuevamente.", 401);

    private IQueryable<Sesion> Abiertas(Guid usuario) =>
        db.Sesiones.Where(x => x.UsuarioId == usuario && !x.Revocada && x.Expira > DateTime.UtcNow);

    public async Task<CuentaRespuesta> Consultar()
    {
        var u = await Usuario();
        var sesiones = await Abiertas(u.Id).AsNoTracking().OrderByDescending(x => x.Inicio).Take(50).ToListAsync();
        return new CuentaRespuesta(u.Id, u.Nombre, u.Login, u.Correo, u.Telefono, u.CreadoEn, u.UltimoAcceso, actor.Comprador,
            u.Cliente?.Nombre, u.Cliente?.RecibeOfertas ?? false, u.Cliente?.RecibeOfertasDesde,
            sesiones.Select(x => new SesionCuenta(x.Id, x.Inicio, x.Expira, string.IsNullOrEmpty(x.Dispositivo) ? "Dispositivo sin identificar" : x.Dispositivo,
                x.Id == actor.SesionId)).ToList());
    }

    /// <summary>Cierra las demás sesiones (por ejemplo, la de un celular perdido) o todas, incluida esta.</summary>
    public Task<SesionesCerradas> CerrarSesiones(bool incluirActual, Guid? sesion = null) => unidad.Ejecutar(async () =>
    {
        var u = await Usuario();
        var q = Abiertas(u.Id);
        if (sesion is Guid una)
            q = q.Where(x => x.Id == una);
        else if (!incluirActual)
            q = q.Where(x => x.Id != actor.SesionId);
        var lista = await q.ToListAsync();
        if (sesion is not null && lista.Count == 0)
            throw new ReglaException("SESION_NO_ENCONTRADA", "Esa sesión ya se cerró o venció.", 404);
        foreach (var s in lista)
            s.Revocada = true;
        auditoria.Registrar(sesion is not null ? "CERRAR_SESION" : incluirActual ? "CERRAR_TODAS_LAS_SESIONES" : "CERRAR_OTRAS_SESIONES",
            "Usuario", u.Id);
        return new SesionesCerradas(lista.Count, lista.Any(x => x.Id == actor.SesionId));
    });

    public Task<SesionesCerradas> CambiarClave(CambiarClavePeticion p) => unidad.Ejecutar(async () =>
    {
        var u = await Usuario();
        if (hasher.VerifyHashedPassword(u, u.HashClave, p.Actual) == PasswordVerificationResult.Failed)
        {
            throw ReglaException.EnCampo("CLAVE_INCORRECTA", "La contraseña actual no es correcta.", "Actual", null);
        }
        if (p.Nueva == p.Actual)
            throw ReglaException.EnCampo("CLAVE_IGUAL", "La nueva contraseña debe ser distinta de la actual.", "Nueva", null);
        u.HashClave = hasher.HashPassword(u, p.Nueva);
        u.IntentosFallidos = 0;
        // Quien tenga la contraseña anterior pierde el acceso: se cierran las demás sesiones y los enlaces de recuperación.
        var otras = await Abiertas(u.Id).Where(x => x.Id != actor.SesionId).ToListAsync();
        foreach (var s in otras) s.Revocada = true;
        foreach (var r in await db.RecuperacionesAcceso.Where(x => x.UsuarioId == u.Id && !x.Invalidado && x.UtilizadoEn == null).ToListAsync())
            r.Invalidado = true;
        auditoria.Registrar("CAMBIAR_CLAVE", "Usuario", u.Id);
        return new SesionesCerradas(otras.Count, false);
    });

    private async Task<Cliente> ClienteDelComprador(Usuario u)
    {
        if (!actor.Comprador || u.Cliente is null)
            throw new ReglaException("COMPRADOR_REQUERIDO", "Esta opción es para las cuentas de comprador.", 403);
        return await Task.FromResult(u.Cliente);
    }

    public Task<CuentaRespuesta> Preferencias(PreferenciasCuentaPeticion p) => unidad.Ejecutar(async () =>
    {
        var u = await Usuario();
        var c = await ClienteDelComprador(u);
        if (c.RecibeOfertas != p.RecibeOfertas)
        {
            (c.RecibeOfertas, c.RecibeOfertasDesde) = (p.RecibeOfertas, p.RecibeOfertas ? DateTime.UtcNow : null);
            auditoria.Registrar(p.RecibeOfertas ? "ACEPTA_OFERTAS" : "NO_ACEPTA_OFERTAS", "Cliente", c.Id);
        }
        await db.SaveChangesAsync();
        return await Consultar();
    });

    /// <summary>
    /// El comprador elimina su cuenta. La cuenta pierde sus datos personales y no vuelve a entrar; sus solicitudes del
    /// portal que no son pedido se cancelan y sus «avísame» también. La ficha de cliente se conserva si tiene pedidos o
    /// cotizaciones (son registros de venta que el negocio debe guardar); si no tiene nada, se borran sus datos y va a la papelera.
    /// </summary>
    public Task<CuentaEliminada> Eliminar(EliminarCuentaPeticion p) => unidad.Ejecutar(async () =>
    {
        var u = await Usuario();
        if (!actor.Comprador)
            throw new ReglaException("CUENTA_DEL_PERSONAL", "Las cuentas del personal las da de baja el administrador en «Usuarios».", 403);
        if (hasher.VerifyHashedPassword(u, u.HashClave, p.Clave) == PasswordVerificationResult.Failed)
        {
            throw ReglaException.EnCampo("CLAVE_INCORRECTA", "La contraseña no es correcta.", "Clave", null);
        }
        var ahora = DateTime.UtcNow;
        var canceladas = 0;
        var conservado = false;
        if (u.Cliente is Cliente c)
        {
            var abiertas = await db.Cotizaciones.Where(x => x.ClienteId == c.Id && x.Canal == CanalSolicitud.PORTAL && x.EliminadoEn == null
                    && (x.Estado == EstadoCotizacion.BORRADOR || x.Estado == EstadoCotizacion.PRESENTADA || x.Estado == EstadoCotizacion.ACEPTADA)
                    && !db.Pedidos.Any(pe => pe.CotizacionId == x.Id)).ToListAsync();
            foreach (var cot in abiertas)
            {
                cot.Estado = EstadoCotizacion.CANCELADA;
                cot.MotivoRespuesta = "Cancelada: el cliente eliminó su cuenta.";
                auditoria.Registrar("CANCELAR_SOLICITUD", "Cotizacion", cot.Id);
            }
            canceladas = abiertas.Count;
            foreach (var aviso in await db.AvisosDisponibilidad.Where(x => x.ClienteId == c.Id && !x.Cancelado && x.AvisadoEn == null).ToListAsync())
                aviso.Cancelado = true;
            (c.RecibeOfertas, c.RecibeOfertasDesde) = (false, null);
            conservado = await db.Cotizaciones.AnyAsync(x => x.ClienteId == c.Id)
                || await db.Pedidos.AnyAsync(x => x.ClienteId == c.Id)
                || await db.Usuarios.AnyAsync(x => x.ClienteId == c.Id && x.Id != u.Id && x.Estado == EstadoUsuario.ACTIVO);
            if (!conservado)
            {
                c.Nombre = "Cliente eliminado";
                (c.Telefono, c.Correo, c.Direccion, c.IdentificacionFiscal, c.Observaciones) = ("", "", "", "", "");
                c.Activo = false;
                (c.EliminadoEn, c.EliminadoPorId, c.MotivoEliminacion) = (ahora, u.Id, MotivoClienteBorrado);
                auditoria.Registrar("ELIMINAR", "Cliente", c.Id);
            }
        }
        foreach (var s in await db.Sesiones.Where(x => x.UsuarioId == u.Id && !x.Revocada).ToListAsync())
            s.Revocada = true;
        foreach (var r in await db.RecuperacionesAcceso.Where(x => x.UsuarioId == u.Id && !x.Invalidado && x.UtilizadoEn == null).ToListAsync())
            r.Invalidado = true;
        var marca = u.Id.ToString("N");
        u.Nombre = "Cuenta eliminada";
        u.Login = "eliminada-" + marca;
        u.Correo = $"eliminada-{marca}@cuenta.invalid";
        u.Telefono = null;
        u.HashClave = hasher.HashPassword(u, Convert.ToHexString(RandomNumberGenerator.GetBytes(32)));
        u.Estado = EstadoUsuario.DESHABILITADO;
        (u.EliminadoEn, u.EliminadoPorId) = (ahora, u.Id);
        u.MotivoEliminacion = string.IsNullOrWhiteSpace(p.Motivo) ? "El titular eliminó su cuenta." : "El titular eliminó su cuenta: " + p.Motivo.Trim();
        auditoria.Registrar("ELIMINAR_CUENTA", "Usuario", u.Id);
        return new CuentaEliminada(conservado, canceladas, conservado
            ? "Tu cuenta fue eliminada. Tus compras quedan registradas en la chanchería como comprobantes de venta."
            : "Tu cuenta y tus datos fueron eliminados.");
    });
}
