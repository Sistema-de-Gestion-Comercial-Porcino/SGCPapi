using Microsoft.EntityFrameworkCore;
using SGCP.Api.Comun;
using SGCP.Api.Contratos.Peticiones;
using SGCP.Api.Contratos.Respuestas;
using SGCP.Api.Datos;
using SGCP.Api.Dominio.Entidades;
using SGCP.Api.Dominio.Enumeraciones;
using SGCP.Api.Seguridad;
namespace SGCP.Api.Servicios;

public class ServicioCatalogo(SgcpContext db, UnidadTrabajo unidad, ServicioAuditoria auditoria, ServicioEliminacion eliminacion, ActorActual actor)
{
    public Task<ClasificacionProducto> Clasificacion(Guid? id, ClasificacionPeticion p) => unidad.Ejecutar(async () =>
    {
        var c = id is null ? new ClasificacionProducto() : await db.ClasificacionesProducto.FindAsync(id) ?? throw new ReglaException("NO_ENCONTRADO",
                "Clasificación no encontrada.",
                404).ConDetalle("Id", null, "Clasificación seleccionada");
        if (id is not null && (c.Familia != p.Familia || c.Nombre != p.Nombre.Trim()) &&
            await db.Lotes.AnyAsync(l => db.Productos.Any(pr => pr.Id == l.ProductoId && pr.ClasificacionProductoId == id)))
            throw new ReglaException("CLASIFICACION_CON_HISTORIAL", "El tipo de carne o derivado ya tiene lotes; crea una clasificación nueva.").ConDetalle("Familia", p.Familia, c.Codigo + " · " + c.Nombre);
        c.Codigo = p.Codigo.Trim().ToUpperInvariant();
        c.Nombre = p.Nombre.Trim();
        c.Familia = p.Familia;
        c.Descripcion = p.Descripcion ?? "";
        if (await db.ClasificacionesProducto.AnyAsync(x => x.Id != c.Id && x.Codigo == c.Codigo))
            throw new ReglaException("CODIGO_DUPLICADO", "El código de clasificación ya existe.").ConDetalle("Codigo", p.Codigo, c.Codigo + " · " + c.Nombre);
        if (id is null)
            db.ClasificacionesProducto.Add(c);
        auditoria.Registrar(id is null ? "CREAR" : "EDITAR", "ClasificacionProducto", c.Id);
        return c;
    });
    public Task<bool> EstadoClasificacion(Guid id, bool activo) => unidad.Ejecutar(async () =>
    {
        var c = await db.ClasificacionesProducto.FindAsync(id) ?? throw new ReglaException("NO_ENCONTRADO",
                "Clasificación no encontrada.",
                404).ConDetalle("Id", null, "Clasificación seleccionada");
        if (activo)
            Validar.NoEliminado(c, $"La clasificación «{c.Nombre}»", "id");
        if (!activo)
        {
            var productos = await db.Productos.Where(x => x.ClasificacionProductoId == id
            && x.Activo).Select(x => x.Nombre).ToArrayAsync();
            if (productos.Length > 0)
                throw new ReglaException("CLASIFICACION_EN_USO",
                "Primero desactiva sus productos.",
                409,
                productos).ConDetalle("Activo", null, c.Codigo + " · " + c.Nombre + ". Productos activos: " + string.Join(", ", productos));
        }
        c.Activo = activo;
        auditoria.Registrar(activo ? "ACTIVAR" : "DESACTIVAR", "ClasificacionProducto", id);
        return true;
    });
    /// <summary>Crea (id null) o edita un producto. <paramref name="nuevoId"/> es el identificador que puso la app al crearlo
    /// sin señal. Si la petición trae la versión que vio quien edita y el producto cambió desde entonces, se rechaza con
    /// PRODUCTO_CAMBIADO (quién y cuándo) para no pisar ese cambio.</summary>
    public Task<Producto> Producto(Guid? id, ProductoPeticion p, Guid? nuevoId = null) => unidad.Ejecutar(async () =>
    {
        if (!await db.ClasificacionesProducto.AnyAsync(x => x.Id == p.ClasificacionProductoId && x.Activo && x.EliminadoEn == null))
            throw new ReglaException("CLASIFICACION_NO_ACTIVA", "Selecciona una clasificación activa.", 400).ConDetalle("ClasificacionProductoId", p.ClasificacionProductoId, "Registro " + p.Nombre);
        var c = id is null ? new Producto { Id = nuevoId ?? Guid.NewGuid(), FechaAlta = DateTime.UtcNow } : await db.Productos.FindAsync(id) ?? throw new ReglaException("NO_ENCONTRADO",
                "Producto no encontrado.",
                404).ConDetalle("ProductoId", null, "Producto seleccionado");
        if (id is not null && p.VersionBase is int vista && vista != c.Version)
            throw await Cambiado(c);
        if (id is not null
            && c.UnidadVenta != p.UnidadVenta
                                        && (await db.PreciosProducto.AnyAsync(x => x.ProductoId == id) || await db.DetallesCotizacion.AnyAsync(x => x.ProductoId == id) || await db.Lotes.AnyAsync(x => x.ProductoId == id)))
            throw new ReglaException("UNIDAD_INCOMPATIBLE", "La unidad tiene precios u operaciones asociados; crea otra presentación.").ConDetalle("UnidadVenta", p.UnidadVenta, c.Codigo + " · " + c.Nombre);
        c.Codigo = p.Codigo.Trim().ToUpperInvariant();
        c.Nombre = p.Nombre.Trim();
        c.Presentacion = p.Presentacion.Trim();
        c.UnidadVenta = p.UnidadVenta;
        c.StockMinimo = p.StockMinimo is > 0 ? p.StockMinimo : null;
        c.Descripcion = p.Descripcion ?? "";
        if (id is not null && c.ClasificacionProductoId != p.ClasificacionProductoId && await db.Lotes.AnyAsync(x => x.ProductoId == id))
            throw new ReglaException("PRODUCTO_CON_HISTORIAL", "No se cambia el tipo de carne o derivado de un producto con lotes.").ConDetalle("ClasificacionProductoId", p.ClasificacionProductoId, c.Codigo + " · " + c.Nombre);
        c.ClasificacionProductoId = p.ClasificacionProductoId;
        if (await db.Productos.AnyAsync(x => x.Id != c.Id && x.Codigo == c.Codigo))
            throw new ReglaException("CODIGO_DUPLICADO", "El código de producto ya existe.").ConDetalle("Codigo", p.Codigo, c.Codigo + " · " + c.Nombre);
        if (id is null)
            db.Productos.Add(c);
        else if (db.Entry(c).State == EntityState.Modified)
            Modificado(c);
        auditoria.Registrar(id is null ? "CREAR" : "EDITAR", "Producto", c.Id);
        return c;
    });

    /// <summary>Marca un cambio de los datos del producto: sube la versión y guarda quién y cuándo.</summary>
    public void Modificado(Producto c)
    {
        c.Version++;
        c.ModificadoEn = DateTime.UtcNow;
        c.ModificadoPorId = actor.Id;
    }

    /// <summary>Error para quien editaba una versión vieja: dice quién cambió el producto y a qué hora.</summary>
    public async Task<ReglaException> Cambiado(Producto c)
    {
        var quien = c.ModificadoPorId is Guid u ? await db.Usuarios.Where(x => x.Id == u).Select(x => x.Nombre).SingleOrDefaultAsync() : null;
        var cuando = c.ModificadoEn is DateTime m ? $" a las {HoraBolivia.Local(m):HH:mm} del {HoraBolivia.Local(m):dd/MM}" : "";
        return new ReglaException("PRODUCTO_CAMBIADO",
            $"{quien ?? "Otra persona"} cambió «{c.Nombre}»{cuando} mientras lo editabas. Revisa sus datos actuales y vuelve a guardar tu cambio.",
            409, new { campo = "versionBase", valor = c.Version, motivo = "El producto cambió", modificadoPor = quien, modificadoEn = c.ModificadoEn });
    }
    /// <summary>Fija o quita el stock mínimo. Lo puede hacer catálogo o quien administra el inventario.</summary>
    public Task<Producto> StockMinimo(Guid id, decimal? minimo) => unidad.Ejecutar(async () =>
    {
        var c = await db.Productos.FindAsync(id) ?? throw new ReglaException("NO_ENCONTRADO", "Producto no encontrado.", 404).ConDetalle("ProductoId", null, "Producto seleccionado");
        Validar.NoEliminado(c, $"El producto «{c.Nombre}»", "id");
        var nuevo = minimo is > 0 ? minimo : null;
        if (c.StockMinimo != nuevo)
        {
            c.StockMinimo = nuevo;
            Modificado(c);
        }
        auditoria.Registrar("EDITAR", "Producto", c.Id);
        return c;
    });
    public Task<bool> EstadoProducto(Guid id, bool activo) => unidad.Ejecutar(async () =>
    {
        var c = await db.Productos.Include(x => x.ClasificacionProducto)
            .SingleOrDefaultAsync(x => x.Id == id) ?? throw new ReglaException("NO_ENCONTRADO", "Producto no encontrado.", 404).ConDetalle("ProductoId", null, "Producto seleccionado");
        if (activo)
            Validar.NoEliminado(c, $"El producto «{c.Nombre}»", "id");
        if (activo && !c.ClasificacionProducto.Activo)
            throw new ReglaException("CLASIFICACION_NO_ACTIVA", "Activa primero su clasificación.").ConDetalle("ClasificacionProductoId", null, c.Codigo + " · " + c.Nombre);
        if (!activo && await db.Existencias.AnyAsync(x => x.ProductoId == id && x.CantidadFisica > 0))
            throw new ReglaException("PRODUCTO_CON_EXISTENCIA", "Resuelve las existencias físicas antes de desactivar el producto.").ConDetalle("Activo", null, c.Codigo + " · " + c.Nombre);
        if (!activo && (await db.DetallesPedido.AnyAsync(x => x.ProductoId == id && x.Pedido.EstadoComercial != EstadoComercial.CANCELADO && x.Pedido.EstadoComercial != EstadoComercial.CERRADO
            && !db.Entregas.Any(e => e.PedidoId == x.PedidoId && e.Estado == EstadoEntrega.ENTREGADA)) || await db.DetallesCotizacion.AnyAsync(x => x.ProductoId == id && (x.Cotizacion.Estado == EstadoCotizacion.BORRADOR || ((x.Cotizacion.Estado == EstadoCotizacion.PRESENTADA || x.Cotizacion.Estado == EstadoCotizacion.ACEPTADA) && x.Cotizacion.VigenteHasta > DateTime.UtcNow)))))
            throw new ReglaException("PRODUCTO_EN_USO", "El producto tiene operaciones comerciales pendientes.").ConDetalle("Activo", null, c.Codigo + " · " + c.Nombre);
        if (c.Activo != activo)
            Modificado(c);
        c.Activo = activo;
        auditoria.Registrar(activo ? "ACTIVAR" : "DESACTIVAR", "Producto", id);
        return true;
    });
    /// <summary>
    /// Clasificación: se borra si nunca tuvo productos; va a la papelera si todos sus productos ya están eliminados;
    /// con productos vigentes se rechaza y se dicen sus nombres.
    /// </summary>
    public Task<EliminacionRespuesta> EliminarClasificacion(Guid id, string? motivo) => unidad.Ejecutar(async () =>
    {
        var c = await db.ClasificacionesProducto.FindAsync(id) ?? throw new ReglaException("NO_ENCONTRADO", "Clasificación no encontrada.", 404);
        var vigentes = await db.Productos.Where(x => x.ClasificacionProductoId == id && x.EliminadoEn == null)
            .OrderBy(x => x.Nombre).Select(x => x.Nombre).ToArrayAsync();
        if (vigentes.Length > 0)
            throw new ReglaException("CLASIFICACION_CON_PRODUCTOS",
                $"«{c.Nombre}» tiene {vigentes.Length} producto(s): {string.Join(", ", vigentes.Take(5))}{(vigentes.Length > 5 ? "…" : "")}. Elimínalos o cámbialos de clasificación primero.",
                409, new { campo = "id", valor = c.Codigo, motivo = "Tiene productos vigentes" });
        var tuvo = await db.Productos.AnyAsync(x => x.ClasificacionProductoId == id);
        c.Activo = false;
        return eliminacion.Eliminar(c, "ClasificacionProducto", id, motivo, ServicioEliminacion.Vinculos((tuvo, "productos eliminados")));
    });
    /// <summary>
    /// Producto: se borra si nunca se usó (sin precios, cotizaciones, pedidos, lotes, existencias, previsiones ni resultados);
    /// con historial va a la papelera y queda inactivo. Se rechaza con existencia física o con pedidos abiertos.
    /// </summary>
    public Task<EliminacionRespuesta> EliminarProducto(Guid id, string? motivo) => unidad.Ejecutar(async () =>
    {
        var c = await db.Productos.FindAsync(id) ?? throw new ReglaException("NO_ENCONTRADO", "Producto no encontrado.", 404);
        var fisica = (await db.Existencias.Where(x => x.ProductoId == id && x.CantidadFisica > 0).Select(x => x.CantidadFisica).ToListAsync()).Sum();
        if (fisica > 0)
            throw new ReglaException("PRODUCTO_CON_EXISTENCIA",
                $"«{c.Nombre}» tiene {fisica:0.###} {c.UnidadVenta} en existencia. Despáchalos o da de baja el stock antes de eliminarlo.",
                409, new { campo = "id", valor = c.Codigo, motivo = "Tiene existencia física" });
        var abiertos = await db.DetallesPedido.Where(x => x.ProductoId == id && x.Pedido.EstadoComercial != EstadoComercial.CANCELADO
                && x.Pedido.EstadoComercial != EstadoComercial.CERRADO
                && !db.Entregas.Any(e => e.PedidoId == x.PedidoId && e.Estado == EstadoEntrega.ENTREGADA)).Select(x => x.Pedido.Codigo).Distinct().ToArrayAsync();
        if (abiertos.Length > 0)
            throw new ReglaException("PRODUCTO_CON_PEDIDOS",
                $"«{c.Nombre}» está en pedidos abiertos: {string.Join(", ", abiertos.Take(5))}. Ciérralos o cancélalos antes de eliminarlo.",
                409, new { campo = "id", valor = c.Codigo, motivo = "Tiene pedidos abiertos" });
        var vinculos = ServicioEliminacion.Vinculos(
            (await db.PreciosProducto.AnyAsync(x => x.ProductoId == id), "precios"),
            (await db.DetallesCotizacion.AnyAsync(x => x.ProductoId == id), "cotizaciones"),
            (await db.DetallesPedido.AnyAsync(x => x.ProductoId == id), "pedidos"),
            (await db.Lotes.AnyAsync(x => x.ProductoId == id), "lotes"),
            (await db.Existencias.AnyAsync(x => x.ProductoId == id), "existencias"),
            (await db.PrevisionesProducto.AnyAsync(x => x.ProductoId == id), "órdenes de producción"),
            (await db.ResultadosProduccion.AnyAsync(x => x.ProductoId == id), "resultados de producción"));
        c.Activo = false;
        return eliminacion.Eliminar(c, "Producto", id, motivo, vinculos);
    });
}
