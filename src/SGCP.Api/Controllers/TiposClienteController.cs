using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SGCP.Api.Comun;
using SGCP.Api.Contratos.Peticiones;
using SGCP.Api.Datos;
using SGCP.Api.Dominio.Entidades;
using SGCP.Api.Dominio.Enumeraciones;
using SGCP.Api.Servicios;
namespace SGCP.Api.Controllers;

public record TipoClienteRespuesta(Guid Id, string Nombre, string Descripcion, bool Activo, int Clientes, int ClientesActivos,
    int PedidosUltimoAnio, decimal VendidoUltimoAnio, decimal Participacion);

/// <summary>
/// Tipos de cliente: catálogo que administra el negocio (Restaurante, Pensión, Consumidor final…). Cada tipo muestra cuántos
/// clientes tiene y cuánto les vendió en los últimos 12 meses, con su parte del total: así se ve a quién le vende más la chanchería.
/// </summary>
[ApiController, Route("api/v1/tipos-cliente"), Authorize, Produces("application/json")]
public class TiposClienteController(SgcpContext db, UnidadTrabajo unidad, ServicioAuditoria auditoria) : ControllerBase
{
    [HttpGet, Authorize(Policy = "clientes.consultar")]
    public async Task<ActionResult<List<TipoClienteRespuesta>>> Listar(bool? activo)
    {
        var tipos = await db.TiposCliente.AsNoTracking().Where(x => activo == null || x.Activo == activo).OrderBy(x => x.Nombre).ToListAsync();
        var clientes = await db.Clientes.AsNoTracking().Vigentes().GroupBy(x => x.Tipo)
            .Select(g => new { Tipo = g.Key, Total = g.Count(), Activos = g.Count(x => x.Activo) }).ToListAsync();
        var desde = DateTime.UtcNow.AddYears(-1);
        var pedidos = db.Pedidos.AsNoTracking().Vigentes().Where(x => x.EstadoComercial != EstadoComercial.CANCELADO && x.Fecha >= desde);
        var cantidad = await (from p in pedidos join c in db.Clientes on p.ClienteId equals c.Id group p by c.Tipo into g
                              select new { Tipo = g.Key, Pedidos = g.Count() }).ToListAsync();
        // SQLite no suma decimales en la consulta: se trae importe por tipo y se suma aquí.
        var importes = await (from cargo in db.Cargos.AsNoTracking().Vigentes()
                              join p in pedidos on cargo.PedidoId equals p.Id
                              join c in db.Clientes on p.ClienteId equals c.Id
                              where !cargo.Anulado
                              select new { c.Tipo, cargo.Importe }).ToListAsync();
        var vendido = importes.GroupBy(x => x.Tipo).ToDictionary(g => g.Key, g => g.Sum(x => x.Importe));
        var total = vendido.Values.Sum();
        return tipos.Select(t => new TipoClienteRespuesta(t.Id, t.Nombre, t.Descripcion, t.Activo,
            clientes.FirstOrDefault(x => x.Tipo == t.Nombre)?.Total ?? 0, clientes.FirstOrDefault(x => x.Tipo == t.Nombre)?.Activos ?? 0,
            cantidad.FirstOrDefault(x => x.Tipo == t.Nombre)?.Pedidos ?? 0, Consultas.Dinero(vendido.GetValueOrDefault(t.Nombre)),
            total > 0 ? Math.Round(vendido.GetValueOrDefault(t.Nombre) * 100 / total, 1) : 0))
            .OrderByDescending(x => x.Activo).ThenByDescending(x => x.VendidoUltimoAnio).ThenBy(x => x.Nombre).ToList();
    }

    [HttpPost, Authorize(Policy = "clientes.administrar")]
    public async Task<IActionResult> Crear(TipoClientePeticion p) => StatusCode(201, new { Id = await Guardar(null, p) });

    /// <summary>Renombrar un tipo actualiza a sus clientes.</summary>
    [HttpPut("{id:guid}"), Authorize(Policy = "clientes.administrar")]
    public async Task<IActionResult> Editar(Guid id, TipoClientePeticion p) => Ok(new { Id = await Guardar(id, p) });

    /// <summary>Un tipo desactivado ya no se ofrece para clientes nuevos; los que lo tienen lo conservan.</summary>
    [HttpPost("{id:guid}/estado"), Authorize(Policy = "clientes.administrar")]
    public async Task<IActionResult> Estado(Guid id, EstadoPeticion p) => Ok(await unidad.Ejecutar(async () =>
    {
        var t = await db.TiposCliente.FindAsync(id) ?? throw new ReglaException("NO_ENCONTRADO", "Tipo de cliente no encontrado.", 404);
        if (!p.Activo && await db.TiposCliente.CountAsync(x => x.Activo && x.Id != id) == 0)
            throw new ReglaException("ULTIMO_TIPO", "Debe quedar al menos un tipo de cliente activo.", 409);
        t.Activo = p.Activo;
        auditoria.Registrar((p.Activo ? "ACTIVAR" : "DESACTIVAR") + " tipo de cliente " + t.Nombre, "TipoCliente", id);
        return true;
    }));

    private Task<Guid> Guardar(Guid? id, TipoClientePeticion p) => unidad.Ejecutar(async () =>
    {
        var nombre = System.Text.RegularExpressions.Regex.Replace(p.Nombre.Trim(), @"\s+", " ");
        if (nombre.Length < 3)
            throw ReglaException.EnCampo("NOMBRE_INVALIDO", "Escribe un nombre de al menos 3 letras.", "Nombre", p.Nombre);
        var t = id is null ? new TipoCliente { CreadoEn = DateTime.UtcNow }
            : await db.TiposCliente.FindAsync(id) ?? throw new ReglaException("NO_ENCONTRADO", "Tipo de cliente no encontrado.", 404);
        var repetido = (await db.TiposCliente.AsNoTracking().Where(x => x.Id != t.Id).Select(x => x.Nombre).ToListAsync())
            .Any(x => string.Equals(x, nombre, StringComparison.OrdinalIgnoreCase));
        if (repetido)
            throw ReglaException.EnCampo("TIPO_DUPLICADO", $"Ya existe el tipo «{nombre}».", "Nombre", p.Nombre, 409);
        if (id is not null && t.Nombre != nombre)
        {
            foreach (var c in await db.Clientes.Where(x => x.Tipo == t.Nombre).ToListAsync())
                c.Tipo = nombre;
            auditoria.Registrar($"RENOMBRAR tipo de cliente {t.Nombre} → {nombre}", "TipoCliente", t.Id);
        }
        t.Nombre = nombre;
        t.Descripcion = p.Descripcion?.Trim() ?? "";
        if (id is null)
        {
            db.TiposCliente.Add(t);
            auditoria.Registrar("CREAR tipo de cliente " + nombre, "TipoCliente", t.Id);
        }
        return t.Id;
    });
}
