using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SGCP.Api.Comun;
using SGCP.Api.Contratos.Peticiones;
using SGCP.Api.Contratos.Respuestas;
using SGCP.Api.Datos;
using SGCP.Api.Dominio.Entidades;
using SGCP.Api.Dominio.Enumeraciones;
using SGCP.Api.Seguridad;
namespace SGCP.Api.Servicios;

public class ServicioUsuarios(SgcpContext db, ActorActual actor, UnidadTrabajo unidad, ServicioAuditoria auditoria, ServicioEliminacion eliminacion)
{
    public IQueryable<Usuario> Consulta() => db.Usuarios.Include(x => x.Roles);
    public bool PuedeGestionar(Usuario u) => actor.Principal.IsInRole("SUPERADMIN") ||
        (u.Id != actor.Id && (actor.Principal.IsInRole("PROPIETARIO") || !u.Roles.Any(r => r.Activo && r.Nombre == "FINANZAS")) &&
         RolesSistema.Nivel(actor.Principal) > u.Roles.Where(r => r.Activo).Select(r => RolesSistema.Nivel(r.Nombre)).DefaultIfEmpty(0).Max());
    private void VerificarGestion(Usuario u)
    {
        if (!PuedeGestionar(u))
            throw new ReglaException("JERARQUIA_ROLES", "No puedes modificar esta cuenta ni tus propios privilegios.", 403).ConDetalle("Roles", null, "Cuenta " + u.Login);
    }
    public static object Vista(Usuario u) => new
    {
        u.Id,
        u.Nombre,
        u.Login,
        u.Correo,
        u.Telefono,
        u.Estado,
        u.UltimoAcceso,
        u.ClienteId,
        Roles = u.Roles.Select(r => new { r.Id, r.Nombre }).ToArray()
    };
    public Task<object> Guardar(Guid? id, UsuarioPeticion p) => unidad.Ejecutar<object>(async () =>
    {
        var u = id is null ? new Usuario { CreadoEn = DateTime.UtcNow } : await Consulta()
            .SingleOrDefaultAsync(x => x.Id == id) ?? throw new ReglaException("NO_ENCONTRADO", "Usuario no encontrado.", 404).ConDetalle("Id", null, "Usuario seleccionado");
        var roles = await db.Roles.Include(x => x.Permisos).Where(x => p.Roles.Contains(x.Id) && x.Activo).ToListAsync();
        if (id is not null) VerificarGestion(u);
        if (roles.Any(r => !RolesSistema.Asignable(actor.Principal, r.Nombre)) && u.ClienteId is null)
            throw new ReglaException("JERARQUIA_ROLES", "No puedes asignar este nivel de acceso.", 403).ConDetalle("Roles", null, "Cuenta " + u.Login);
        if (roles.Count != p.Roles.Distinct().Count() || roles.Count == 0)
            throw new ReglaException("ROLES_INVALIDOS", "Selecciona responsabilidades habilitadas.", 400).ConDetalle("Roles", null, "Cuenta " + u.Login);
        if (roles.Any(x => x.Nombre == "COMPRADOR") && (id is null || u.ClienteId is null || roles.Count != 1))
            throw new ReglaException("ROL_COMPRADOR",
                    "La cuenta del comprador se crea mediante registro público y no recibe responsabilidades internas.",
                    400).ConDetalle("Roles", null, "Cuenta " + u.Login);
        if (u.ClienteId is not null && roles.Any(x => x.Nombre != "COMPRADOR"))
            throw new ReglaException("CUENTA_COMPRADOR", "La cuenta comercial del comprador no puede convertirse en cuenta interna.").ConDetalle("Roles", null, "Cuenta " + u.Login);
        if (!actor.Tiene("usuarios.administrar") && roles.SelectMany(x => x.Permisos).Any(x => !actor.Tiene(x.Codigo)))
            throw new ReglaException("SIN_PERMISO", "No puedes asignar permisos que no posees.", 403).ConDetalle("", null, "Cuenta " + u.Login);
        if (id is not null
            && u.Estado == EstadoUsuario.ACTIVO
            && u.Roles.Any(x => x.Nombre == "SUPERADMIN")
            && !roles.Any(x => x.Nombre == "SUPERADMIN"))
            await ProtegerAdministrador(u.Id);
        u.Nombre = p.Nombre.Trim();
        u.Login = p.Login.Trim().ToLowerInvariant();
        u.Correo = p.Correo.Trim().ToLowerInvariant();
        u.Telefono = p.Telefono?.Trim();
        u.Roles = roles;
        if (await db.Usuarios.AnyAsync(x => x.Id != u.Id && x.Login == u.Login))
            throw new ReglaException("USUARIO_DUPLICADO", "Ese usuario (login) ya está registrado. Elige otro login.").ConDetalle("Login", p.Login, "Cuenta " + u.Login);
        if (await db.Usuarios.AnyAsync(x => x.Id != u.Id && x.Correo == u.Correo))
            throw new ReglaException("USUARIO_DUPLICADO", $"El correo “{p.Correo}” ya está registrado. Revisa la cuenta existente o utiliza otro correo.").ConDetalle("Correo", p.Correo, "Cuenta " + u.Login);
        if (id is null && string.IsNullOrWhiteSpace(p.Clave))
            throw new ReglaException("CLAVE_REQUERIDA", "Define una contraseña inicial.", 400).ConDetalle("Clave", null, "Cuenta " + u.Login);
        if (!string.IsNullOrEmpty(p.Clave))
        {
            if (p.Clave.Length < 10)
                throw new ReglaException("CLAVE_CORTA",
                "La contraseña requiere 10 caracteres.",
                400).ConDetalle("Clave", null, "Cuenta " + u.Login);
            u.HashClave = new PasswordHasher<Usuario>().HashPassword(u,
                p.Clave);
        }
        if (id is null)
            db.Usuarios.Add(u);
        else
            foreach (var s in await db.Sesiones.Where(x => x.UsuarioId == u.Id).ToListAsync())
                s.Revocada = true;
        auditoria.Registrar(id is null ? "CREAR" : "EDITAR_PERMISOS", "Usuario", u.Id);
        return Vista(u);
    });
    public Task<bool> Estado(Guid id, EstadoUsuario estado) => unidad.Ejecutar(async () =>
    {
        var u = await Consulta()
            .SingleOrDefaultAsync(x => x.Id == id) ?? throw new ReglaException("NO_ENCONTRADO", "Usuario no encontrado.", 404).ConDetalle("Id", null, "Usuario seleccionado");
        VerificarGestion(u);
        if (estado == EstadoUsuario.ACTIVO)
            Validar.NoEliminado(u, $"La cuenta «{u.Login}»", "id");
        if (u.Estado == EstadoUsuario.ACTIVO && estado != EstadoUsuario.ACTIVO && u.Roles.Any(x => x.Nombre == "SUPERADMIN"))
            await ProtegerAdministrador(id);
        u.Estado = estado;
        if (estado == EstadoUsuario.ACTIVO)
            u.IntentosFallidos = 0;
        foreach (var s in await db.Sesiones.Where(x => x.UsuarioId == id).ToListAsync())
            s.Revocada = true;
        auditoria.Registrar("ESTADO_" + estado, "Usuario", id);
        return true;
    });
    /// <summary>
    /// Usuario: se borra si nunca inició sesión ni tiene nada a su cargo; con historial va a la papelera, queda deshabilitado
    /// y se cierran sus sesiones. No se elimina la propia cuenta ni el último superadministrador activo.
    /// </summary>
    public Task<EliminacionRespuesta> Eliminar(Guid id, string? motivo) => unidad.Ejecutar(async () =>
    {
        var u = await Consulta().Include(x => x.Sesiones).Include(x => x.Recuperaciones)
            .SingleOrDefaultAsync(x => x.Id == id) ?? throw new ReglaException("NO_ENCONTRADO", "Usuario no encontrado.", 404);
        ServicioEliminacion.Motivo(motivo);
        if (u.Id == actor.Id)
            throw new ReglaException("USUARIO_PROPIO", "No puedes eliminar tu propia cuenta. Pide a otro superadministrador o propietario que lo haga.",
                409, new { campo = "id", valor = u.Login, motivo = "Cuenta propia" });
        VerificarGestion(u);
        if (u.EliminadoEn is null && u.Estado == EstadoUsuario.ACTIVO && u.Roles.Any(x => x.Nombre == "SUPERADMIN"))
            await ProtegerAdministrador(id);
        var aCargo = await db.Rutas.AnyAsync(x => x.ResponsableId == id) || await db.Entregas.AnyAsync(x => x.ResponsableId == id)
            || await db.Pagos.AnyAsync(x => x.ResponsableId == id) || await db.CondicionesPago.AnyAsync(x => x.ResponsableId == id)
            || await db.ComprobantesFiscales.AnyAsync(x => x.ResponsableId == id) || await db.Incidencias.AnyAsync(x => x.ResponsableId == id)
            || await db.OrdenesProduccion.AnyAsync(x => x.ResponsableId == id) || await db.InsumosProduccion.AnyAsync(x => x.ResponsableId == id)
            || await db.ControlesSanitarios.AnyAsync(x => x.ResponsableId == id) || await db.ControlesFrio.AnyAsync(x => x.ResponsableId == id)
            || await db.Pesajes.AnyAsync(x => x.ResponsableId == id) || await db.EntradasInventario.AnyAsync(x => x.ResponsableId == id)
            || await db.Reservas.AnyAsync(x => x.ResponsableId == id) || await db.MovimientosStock.AnyAsync(x => x.ResponsableId == id);
        var vinculos = ServicioEliminacion.Vinculos(
            (u.UltimoAcceso is not null || u.Sesiones.Count > 0, "inicios de sesión"),
            (await db.RegistrosAuditoria.AnyAsync(x => x.UsuarioId == id), "auditoría"),
            (aCargo, "operaciones a su cargo"),
            (u.ClienteId is not null, "cliente asociado"));
        if (vinculos.Length > 0 && u.EliminadoEn is null)
        {
            u.Estado = EstadoUsuario.DESHABILITADO;
            foreach (var sesion in u.Sesiones.Where(x => !x.Revocada))
                sesion.Revocada = true;
        }
        if (vinculos.Length == 0)
            u.Roles.Clear();
        return eliminacion.Eliminar(u, "Usuario", id, motivo, vinculos, u.Recuperaciones);
    });
    private async Task ProtegerAdministrador(Guid id)
    {
        if (!await db.Usuarios.AnyAsync(x => x.Id != id
            && x.Estado == EstadoUsuario.ACTIVO
            && x.Roles.Any(r => r.Nombre == "SUPERADMIN" && r.Activo)))
            throw new ReglaException("ULTIMO_ADMINISTRADOR", "Debe permanecer al menos un superadmin habilitado.").ConDetalle("Estado", null, "Cuenta seleccionada");
    }
}
