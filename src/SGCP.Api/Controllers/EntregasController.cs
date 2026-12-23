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


[ApiController, Route("api/v1"), Authorize]
public class EntregasController(SgcpContext db, ServicioEntregas servicio, SGCP.Api.Seguridad.ActorActual actor) : ControllerBase
{
    [HttpGet("transportes"), Authorize(Policy = "entregas.administrar")]
    public async Task<IActionResult> Transportes(Guid? id, string? busqueda, bool? activo, int pagina = 1, int tamanoPagina = 20)
    {
        var b = Consultas.Texto(busqueda);
        return Ok(await db.Transportes.AsNoTracking().Vigentes().Where(x => (id == null || x.Id == id) && (activo == null || x.Activo == activo)
                && (b == null || x.Codigo.Contains(b) || x.Transportista.Contains(b) || x.Placa.Contains(b) || x.DescripcionVehiculo.Contains(b)))
            .OrderBy(x => x.Codigo).Paginar(pagina, tamanoPagina));
    }
    [HttpPost("transportes"), Authorize(Policy = "entregas.administrar")]
    public async Task<IActionResult> Transporte(TransportePeticion p) => StatusCode(201, new { Id = await servicio.Transporte(null, p) });
    [HttpPut("transportes/{id:guid}"), Authorize(Policy = "entregas.administrar")]
    public async Task<IActionResult> Editar(Guid id, TransportePeticion p) => Ok(new { Id = await servicio.Transporte(id, p) });
    [HttpPost("transportes/{id:guid}/estado"), Authorize(Policy = "entregas.administrar")]
    public async Task<IActionResult> Estado(Guid id, EstadoPeticion p)
    {
        await servicio.EstadoTransporte(id, p.Activo);
        return NoContent();
    }
    /// <summary>Elimina un transporte: definitivo si nunca tuvo rutas; si no, a la papelera e inactivo. No mientras esté en reparto.</summary>
    /// <param name="id">Transporte.</param>
    /// <param name="motivo">Motivo de la eliminación (obligatorio, hasta 1000 caracteres).</param>
    [HttpDelete("transportes/{id:guid}"), Authorize(Policy = "registros.eliminar")]
    public async Task<IActionResult> EliminarTransporte(Guid id, string? motivo) => Ok(await servicio.EliminarTransporte(id, motivo));
    /// <summary>Quién puede responder por la entrega: a domicilio solo un repartidor (ENTREGA); en retiro en local, el vendedor
    /// (VENTAS) que atiende o, si está libre en el local, un repartidor. Sin modalidad devuelve ambos con su rol.</summary>
    [HttpGet("responsables-entrega"), Authorize(Policy = "entregas.atender")]
    public async Task<IActionResult> Responsables(ModalidadEntrega? modalidad = null) => Ok(await db.Usuarios.AsNoTracking()
        .Where(x => x.Estado == EstadoUsuario.ACTIVO && x.Roles.Any(r => r.Nombre == "ENTREGA" ||
            (modalidad != ModalidadEntrega.DOMICILIO && r.Nombre == "VENTAS")))
        .OrderBy(x => x.Nombre)
        .Select(x => new { x.Id, x.Nombre, Rol = x.Roles.Any(r => r.Nombre == "ENTREGA") ? "ENTREGA" : "VENTAS" }).ToListAsync());
    [HttpGet("rutas"), Authorize(Policy = "entregas.administrar")]
    public async Task<IActionResult> Rutas(Guid? id, string? ids, EstadoRuta? estado, string? busqueda, DateOnly? desde, DateOnly? hasta,
        int pagina = 1, int tamanoPagina = 20)
    {
        var lista = Consultas.Ids(ids);
        var b = Consultas.Texto(busqueda);
        var (inicio, fin) = Consultas.Rango(desde, hasta);
        return Ok(await RutasFiltradas(id, lista, estado)
            .Where(x => (inicio == null || x.Fecha >= inicio) && (fin == null || x.Fecha < fin))
            .Where(x => b == null || x.Codigo.Contains(b) || x.Zona.Contains(b)
                || db.Transportes.Any(t => t.Id == x.TransporteId && (t.Codigo.Contains(b) || t.Placa.Contains(b) || t.Transportista.Contains(b)))
                || db.Usuarios.Any(u => u.Id == x.ResponsableId && u.Nombre.Contains(b)))
            .Paginar(pagina, tamanoPagina));
    }
    private IQueryable<Ruta> RutasFiltradas(Guid? id, Guid[]? lista, EstadoRuta? estado) => db.Rutas.AsNoTracking().Vigentes()
        .Where(x => (id == null || x.Id == id) && (lista == null || lista.Contains(x.Id)) && (estado == null || x.Estado == estado))
        .Where(x => actor.GestionGlobal || actor.Principal.IsInRole("ADMINISTRADOR") || x.ResponsableId == actor.Id)
        .OrderByDescending(x => x.Fecha).ThenBy(x => x.Id);
    [HttpPost("rutas"), Authorize(Policy = "entregas.administrar")]
    public async Task<IActionResult> Ruta(RutaPeticion p) => StatusCode(201, new { Id = await servicio.CrearRuta(p) });
    /// <summary>Elimina una ruta: definitiva si no tiene entregas; si no, a la papelera. No mientras esté en reparto.</summary>
    /// <param name="id">Ruta.</param>
    /// <param name="motivo">Motivo de la eliminación (obligatorio, hasta 1000 caracteres).</param>
    [HttpDelete("rutas/{id:guid}"), Authorize(Policy = "registros.eliminar")]
    public async Task<IActionResult> EliminarRuta(Guid id, string? motivo) => Ok(await servicio.EliminarRuta(id, motivo));
    // El repartidor finaliza su propia ruta (app); la gestión de rutas puede finalizar cualquiera.
    [HttpPost("rutas/{id:guid}/finalizar"), Authorize(Policy = "rutas.finalizar")]
    public async Task<IActionResult> Finalizar(Guid id)
    {
        await servicio.FinalizarRuta(id);
        return NoContent();
    }
    [HttpGet("entregas"), Authorize(Policy = "entregas.atender")]
    // Incluye el código del pedido y el cliente: quien solo atiende sus entregas no consulta pedidos.
    public async Task<IActionResult> Entregas(Guid? id, Guid? pedidoId, string? ids, EstadoEntrega? estado, string? busqueda, ModalidadEntrega? modalidad,
        DateOnly? desde, DateOnly? hasta, int pagina = 1, int tamanoPagina = 20)
    {
        var lista = Consultas.Ids(ids);
        var (inicio, fin) = Consultas.Rango(desde, hasta);
        return await ListarEntregas(id, pedidoId, lista, estado, Consultas.Texto(busqueda), modalidad, inicio, fin, pagina, tamanoPagina);
    }
    private async Task<IActionResult> ListarEntregas(Guid? id, Guid? pedidoId, Guid[]? lista, EstadoEntrega? estado, string? b, ModalidadEntrega? modalidad,
        DateTime? inicio, DateTime? fin, int pagina, int tamanoPagina) => Ok(await (
        from x in db.Entregas.AsNoTracking().Vigentes()
        where (id == null || x.Id == id) && (pedidoId == null || x.PedidoId == pedidoId) && (lista == null || lista.Contains(x.Id)) && (estado == null || x.Estado == estado)
        where (modalidad == null || x.Modalidad == modalidad) && (inicio == null || x.FechaPrevista >= inicio) && (fin == null || x.FechaPrevista < fin)
        where actor.GestionGlobal || actor.Principal.IsInRole("ADMINISTRADOR") || x.ResponsableId == actor.Id
        join p in db.Pedidos on x.PedidoId equals p.Id
        join c in db.Clientes on p.ClienteId equals c.Id
        where b == null || p.Codigo.Contains(b) || c.Nombre.Contains(b) || x.Receptor.Contains(b)
        orderby x.FechaPrevista descending, x.Id
        select new
        {
            x.Id, x.PedidoId, x.RutaId, x.ResponsableId, x.Modalidad, x.Estado, x.Version, x.FechaPrevista, x.FechaReal,
            x.FechaConfirmacion, x.Receptor, x.ObservacionRecepcion, x.ResolucionComercial, x.ResueltaEn, x.OrdenEnRuta, PedidoCodigo = p.Codigo, Cliente = c.Nombre,
            // Sprint 6: con el código de seguimiento quien prepara o despacha avisa al cliente sin consultar pedidos.
            p.CodigoSeguimiento, p.ClienteId,
            // H-10: el repartidor no consulta rutas; el código y la zona de la ruta de su entrega vienen aquí.
            RutaCodigo = db.Rutas.Where(r => r.Id == x.RutaId).Select(r => r.Codigo).FirstOrDefault(),
            RutaZona = db.Rutas.Where(r => r.Id == x.RutaId).Select(r => r.Zona).FirstOrDefault()
        }).Paginar(pagina, tamanoPagina));
    [HttpPost("entregas"), Authorize(Policy = "entregas.atender")]
    public async Task<IActionResult> Preparar(EntregaPeticion p) => StatusCode(201, new { Id = await servicio.Preparar(p) });
    [HttpDelete("entregas/{id:guid}"), Authorize(Policy = "registros.eliminar")]
    public async Task<IActionResult> EliminarEntrega(Guid id, string? motivo) => Ok(await servicio.EliminarEntrega(id, motivo));
    [HttpPost("entregas/{id:guid}/despachar"), Authorize(Policy = "entregas.atender")]
    public async Task<IActionResult> Despachar(Guid id)
    {
        await servicio.Despachar(id);
        return NoContent();
    }
    [HttpPost("entregas/{id:guid}/reasignar"), Authorize(Policy = "entregas.administrar"), Authorize(Policy = "entregas.revisar")]
    public async Task<IActionResult> Reasignar(Guid id, ReasignarPeticion p)
    {
        await servicio.Reasignar(id, p);
        return NoContent();
    }
    [HttpGet("mis-entregas"), Authorize(Policy = "entregas.repartir")]
    public async Task<IActionResult> Asignadas()
    {
        var entregas = await (from e in db.Entregas.AsNoTracking()
                              join p in db.Pedidos on e.PedidoId equals p.Id
                              join c in db.Clientes on p.ClienteId equals c.Id
                              where e.ResponsableId == actor.Id && e.Estado == EstadoEntrega.DESPACHADA && e.Modalidad == ModalidadEntrega.DOMICILIO
                              orderby e.FechaPrevista, e.OrdenEnRuta
                              select new
                              {
                                  e.Id,
                                  e.Version,
                                  e.PedidoId,
                                  Pedido = p.Codigo,
                                  e.RutaId,
                                  e.Modalidad,
                                  e.FechaPrevista,
                                  e.Estado,
                                  e.ResponsableId,
                                  Cliente = c.Nombre,
                                  c.Direccion,
                                  c.Telefono
                              }).Take(200).ToListAsync();
        var ids = entregas.Select(x => x.PedidoId).ToArray();
        var detalles = await db.DetallesPedido.AsNoTracking().Where(x => ids.Contains(x.PedidoId))
            .Select(x => new { x.PedidoId, x.ProductoId, Producto = x.Producto.Nombre, x.CantidadConfirmada, x.Unidad }).ToListAsync();
        return Ok(new
        {
            Entregas = entregas,
            Detalles = detalles
        });
    }
}

[ApiController, Route("api/v1/recepciones"), Authorize]
public class RecepcionesController(SgcpContext db, ServicioEntregas servicio, SGCP.Api.Seguridad.ActorActual actor) : ControllerBase
{
    [HttpPost("sincronizar"), Authorize(Policy = "entregas.atender"), RequestSizeLimit(12582912)]
    public async Task<IActionResult> Sincronizar(SincronizarPeticion p) => Ok(new { Resultados = await servicio.Sincronizar(p) });
    [HttpGet("conflictos"), Authorize(Policy = "entregas.revisar")]
    public async Task<IActionResult> Conflictos(string? busqueda, int pagina = 1, int tamanoPagina = 20)
    {
        var b = Consultas.Texto(busqueda);
        return Ok(await (from r in db.Recepciones.AsNoTracking()
                  join e in db.Entregas on r.EntregaId equals e.Id
                  join p in db.Pedidos on e.PedidoId equals p.Id
                  where r.Estado == EstadoRecepcion.CONFLICTO
                  where b == null || p.Codigo.Contains(b) || r.Receptor.Contains(b) || r.MotivoConflicto.Contains(b)
                      || db.Clientes.Any(c => c.Id == p.ClienteId && c.Nombre.Contains(b))
                      || db.Usuarios.Any(u => u.Id == r.AutorId && u.Nombre.Contains(b))
                  orderby r.FechaSincronizacion, r.Id
                  // Versión y estado actuales de la entrega: Ventas los necesita para revisar (VersionActual)
                  // sin tener entregas.administrar.
                  select new
                  {
                      r.Id,
                      r.EntregaId,
                      r.ClaveUnica,
                      r.VersionBase,
                      r.AutorId,
                      r.FechaReal,
                      r.FechaSincronizacion,
                      r.PesoRecibido,
                      r.Unidad,
                      r.Conforme,
                      r.Receptor,
                      r.Observacion,
                      r.Estado,
                      r.MotivoConflicto,
                      r.RevisadaPorId,
                      r.RevisadaEn,
                      r.Resolucion,
                      VersionEntrega = e.Version,
                      EstadoEntrega = e.Estado,
                      e.PedidoId,
                      Pedido = p.Codigo
                  }).Paginar(pagina, tamanoPagina));
    }
    [HttpPost("{id:guid}/revisar"), Authorize(Policy = "entregas.revisar")]
    public async Task<IActionResult> Revisar(Guid id, RevisarRecepcionPeticion p)
    {
        await servicio.Revisar(id, p);
        return NoContent();
    }
    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Ver(Guid id)
    {
        var (r, e) = await Acceso(id);
        var evidencias = await db.EvidenciasRecepcion.AsNoTracking().Where(x => x.RecepcionId == id)
            .Select(x => new { x.Id, x.Tipo, x.Sha256 }).ToListAsync();
        return Ok(new
        {
            Recepcion = new
            {
                r.Id,
                r.EntregaId,
                r.ClaveUnica,
                r.VersionBase,
                r.AutorId,
                r.FechaReal,
                r.FechaSincronizacion,
                r.PesoRecibido,
                r.Unidad,
                r.Conforme,
                r.Receptor,
                r.Observacion,
                r.Estado,
                r.MotivoConflicto,
                r.RevisadaPorId,
                r.RevisadaEn,
                r.Resolucion
            },
            Entrega = new
            {
                e.Id,
                e.Version,
                e.Estado,
                e.PedidoId
            },
            Evidencias = evidencias
        });
    }
    [HttpGet("{id:guid}/evidencias/{evidenciaId:guid}")]
    public async Task<IActionResult> Evidencia(Guid id, Guid evidenciaId)
    {
        await Acceso(id);
        var e = await db.EvidenciasRecepcion.AsNoTracking().SingleOrDefaultAsync(x => x.Id == evidenciaId && x.RecepcionId == id)
            ?? throw new ReglaException("NO_ENCONTRADO", "Evidencia no encontrada.", 404).ConDetalle("Id", null, "Evidencia seleccionada");
        Response.Headers["Cache-Control"] = "no-store";
        return File(e.Contenido, e.Tipo, e.Id + (e.Tipo == "image/png" ? ".png" : ".jpg"));
    }
    private async Task<(Recepcion Recepcion, Entrega Entrega)> Acceso(Guid id)
    {
        var r = await db.Recepciones.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id)
            ?? throw new ReglaException("NO_ENCONTRADO", "Recepción no encontrada.", 404).ConDetalle("Id", null, "Recepción seleccionada");
        var e = await servicio.Obtener(r.EntregaId);
        if (actor.Comprador)
        {
            var cliente = await db.Pedidos.Where(x => x.Id == e.PedidoId).Select(x => x.ClienteId).SingleAsync();
            actor.VerCliente(cliente);
        }
        else if (!actor.Tiene("entregas.revisar") && e.ResponsableId != actor.Id && r.AutorId != actor.Id)
            throw new ReglaException("SIN_PERMISO", "No tienes acceso a esta recepción.", 403).ConDetalle("", null, "Registro seleccionado");
        return (r, e);
    }
}
