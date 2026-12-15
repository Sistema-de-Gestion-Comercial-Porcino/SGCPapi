using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SGCP.Api.Comun;
using SGCP.Api.Contratos.Peticiones;
using SGCP.Api.Datos;
using SGCP.Api.Dominio.Enumeraciones;
using SGCP.Api.Seguridad;
using SGCP.Api.Servicios;
namespace SGCP.Api.Controllers;

[ApiController, Route("api/v1/usuarios"), Authorize(Policy = "usuarios.consultar")]
public class UsuariosController(ServicioUsuarios servicio) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Listar(string? busqueda, EstadoUsuario? estado, Guid? rol, int pagina = 1, int tamanoPagina = 20)
    {
        var q = servicio.Consulta().AsNoTracking().Vigentes();
        if (!string.IsNullOrWhiteSpace(busqueda))
            q = q.Where(x => x.Nombre.Contains(busqueda) || x.Login.Contains(busqueda));
        if (estado is not null)
            q = q.Where(x => x.Estado == estado);
        if (rol is not null)
            q = q.Where(x => x.Roles.Any(r => r.Id == rol));
        var r = await q.OrderBy(x => x.Nombre).ThenBy(x => x.Id).Paginar(pagina, tamanoPagina);
        return Ok(new
        {
            Elementos = r.Elementos.Select(ServicioUsuarios.Vista),
            r.Pagina,
            r.TamanoPagina,
            r.TotalRegistros,
            r.TotalPaginas
        });
    }
    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Ver(Guid id) => Ok(ServicioUsuarios.Vista(await servicio.Consulta().SingleOrDefaultAsync(x => x.Id == id) ?? throw new ReglaException("NO_ENCONTRADO",
            "Usuario no encontrado.",
            404).ConDetalle("Id", null, "Usuario seleccionado")));
    [HttpPost,
            Authorize(Policy = "usuarios.administrar")]
    public async Task<IActionResult> Crear(UsuarioPeticion p) => StatusCode(201,
            await servicio.Guardar(null, p));
    [HttpPut("{id:guid}"),
            Authorize(Policy = "usuarios.administrar")]
    public async Task<IActionResult> Editar(Guid id,
            UsuarioPeticion p) => Ok(await servicio.Guardar(id, p));
    /// <summary>Elimina una cuenta: definitiva si nunca inició sesión ni tiene operaciones; si no, a la papelera y deshabilitada.</summary>
    /// <param name="id">Cuenta.</param>
    /// <param name="motivo">Motivo de la eliminación (obligatorio, hasta 1000 caracteres).</param>
    [HttpDelete("{id:guid}"), Authorize(Policy = "registros.eliminar")]
    public async Task<IActionResult> Eliminar(Guid id, string? motivo) => Ok(await servicio.Eliminar(id, motivo));
    [HttpPost("{id:guid}/estado"),
            Authorize(Policy = "usuarios.administrar")]
    public async Task<IActionResult> Estado(Guid id,
            EstadoUsuarioPeticion p)
    { await servicio.Estado(id, p.Estado); return NoContent(); }
}
[ApiController, Authorize(Policy = "usuarios.consultar")]
public class RolesController(SgcpContext db, ActorActual actor) : ControllerBase
{
    [HttpGet("api/v1/roles")]
    public async Task<IActionResult> Roles(bool asignables = false) => Ok((await db.Roles.Where(x => x.Activo).OrderBy(x => x.Nombre).Select(x => new
    {
        x.Id,
        x.Nombre,
        x.Descripcion,
        x.Activo,
        Permisos = x.Permisos.Select(p => p.Codigo).ToArray()
    }).ToListAsync()).Where(x => !asignables || RolesSistema.Asignable(actor.Principal, x.Nombre)));
    [HttpGet("api/v1/permisos")]
    public async Task<IActionResult> Permisos() => Ok(await db.Permisos.OrderBy(x => x.Codigo).Select(x => new
    {
        x.Id,
        x.Codigo,
        x.Descripcion,
        x.Modulo,
        x.Accion
    }).ToListAsync());
    [HttpGet("api/v1/auditoria"), Authorize(Policy = "auditoria.consultar")]
    // H-12: filtros por usuario (login o nombre), módulo (entidad), acción y rango de fechas UTC [desde, hasta).
    public async Task<IActionResult> Auditoria(string? usuario, string? modulo, string? accion, DateTime? desde, DateTime? hasta,
        int pagina = 1, int tamanoPagina = 20)
    {
        if (desde is not null && hasta is not null && hasta <= desde)
            throw new ReglaException("FILTRO_INVALIDO", "La fecha «hasta» tiene que ser posterior a «desde».", 400).ConDetalle("Hasta", hasta, "Registro seleccionado");
        var q = db.RegistrosAuditoria.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(usuario))
            q = q.Where(x => x.Usuario.Login.Contains(usuario.Trim()) || x.Usuario.Nombre.Contains(usuario.Trim()));
        if (!string.IsNullOrWhiteSpace(modulo))
            q = q.Where(x => x.Entidad == modulo.Trim());
        if (!string.IsNullOrWhiteSpace(accion))
            q = q.Where(x => x.Operacion.Contains(accion.Trim()));
        if (desde is not null)
        {
            var inicio = Consultas.Utc(desde.Value);
            q = q.Where(x => x.Fecha >= inicio);
        }
        if (hasta is not null)
        {
            var fin = Consultas.Utc(hasta.Value);
            q = q.Where(x => x.Fecha < fin);
        }
        return Ok(await q.OrderByDescending(x => x.Fecha).ThenBy(x => x.Id).Select(x => new
        {
            x.Id,
            x.Fecha,
            x.Operacion,
            x.Entidad,
            x.EntidadId,
            Usuario = x.Usuario.Login,
            NombreUsuario = x.Usuario.Nombre
        }).Paginar(pagina, tamanoPagina));
    }

    /// <summary>Módulos (entidades) que aparecen en la auditoría, para el filtro de la pantalla.</summary>
    [HttpGet("api/v1/auditoria/modulos"), Authorize(Policy = "auditoria.consultar")]
    public async Task<IActionResult> Modulos() => Ok(await db.RegistrosAuditoria.AsNoTracking().Select(x => x.Entidad).Distinct().OrderBy(x => x).ToListAsync());
}

/// <summary>Nombre visible de las cuentas del personal, para mostrar quién registró cada operación. Solo id y nombre:
/// sin login, correo, teléfono ni documento. No incluye clientes compradores.</summary>
[ApiController, Route("api/v1/usuarios/nombres"), Authorize]
public class NombresUsuariosController(SgcpContext db, ActorActual actor) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Listar()
    {
        if (actor.Principal.IsInRole("COMPRADOR") && !actor.Principal.Claims.Any(c => c.Type == "permiso" && c.Value == "operacion.consultar"))
            return Forbid();
        return Ok(await db.Usuarios.AsNoTracking()
            .Where(x => x.Roles.Any(r => r.Nombre != "COMPRADOR"))
            .OrderBy(x => x.Nombre)
            .Select(x => new { x.Id, x.Nombre }).ToListAsync());
    }
}
