using Microsoft.EntityFrameworkCore;
using SGCP.Api.Comun;
using SGCP.Api.Contratos.Peticiones;
using SGCP.Api.Contratos.Respuestas;
using SGCP.Api.Datos;
using SGCP.Api.Dominio.Entidades;
using SGCP.Api.Seguridad;
namespace SGCP.Api.Servicios;

/// <summary>
/// Precios por vigencia. Sprint 6: un precio rige desde que llega al servidor, nunca hacia atrás. Si el inicio pedido ya pasó
/// (por ejemplo, el dueño lo escribió a las 10:00 sin señal y lo subió a las 13:00), rige desde la llegada; así el historial
/// dice el precio que de verdad vio el cliente a cada hora. Se puede programar uno para más adelante. Una vigencia que ya
/// empezó no se corrige: se abre otra.
/// </summary>
public class ServicioPrecios(SgcpContext db, UnidadTrabajo unidad, ServicioAuditoria auditoria, ServicioEliminacion eliminacion, ActorActual actor, TimeProvider reloj)
{
    public async Task<PrecioProducto?> Vigente(Guid producto, DateTime? fecha = null)
    {
        var ahora = fecha ?? DateTime.UtcNow;
        return await db.PreciosProducto.Vigentes().Where(x => x.ProductoId == producto
            && x.VigenteDesde <= ahora
            && (x.VigenteHasta == null || x.VigenteHasta > ahora))
            .OrderByDescending(x => x.VigenteDesde)
            .FirstOrDefaultAsync();
    }
    /// <summary>Abre una vigencia. <paramref name="escritoEn"/> es la hora del teléfono en que se escribió sin señal.</summary>
    public Task<PrecioProducto> Abrir(Guid producto, PrecioPeticion p, DateTime? escritoEn = null) => unidad.Ejecutar(async () =>
    {
        Validar(p);
        if (!await db.Productos.AnyAsync(x => x.Id == producto && x.Activo))
            throw new ReglaException("PRODUCTO_NO_ACTIVO", "Selecciona un producto activo.").ConDetalle("ProductoId", null, "Vigencia del producto seleccionado");
        var ahora = reloj.GetUtcNow().UtcDateTime;
        var inicio = Consultas.Utc(p.VigenteDesde);
        if (inicio < ahora)
            inicio = ahora;
        var historial = await db.PreciosProducto.Vigentes().Where(x => x.ProductoId == producto).ToListAsync();
        if (historial.Any(x => x.VigenteDesde >= inicio || x.VigenteHasta > inicio))
            throw new ReglaException("VIGENCIA_SUPERPUESTA", "La nueva vigencia debe comenzar después de las anteriores.").ConDetalle("VigenteDesde", p.VigenteDesde, "Vigencia del producto seleccionado");
        var anterior = historial.SingleOrDefault(x => x.VigenteHasta == null);
        if (anterior is not null)
        { anterior.VigenteHasta = inicio; await db.SaveChangesAsync(); }
        var n = new PrecioProducto
        {
            ProductoId = producto,
            CostoReferencia = p.CostoReferencia,
            PrecioVenta = p.PrecioVenta,
            VigenteDesde = inicio,
            RegistradoEn = ahora,
            RegistradoPorId = actor.Id,
            EscritoEn = escritoEn is null ? null : Consultas.Utc(escritoEn.Value)
        };
        db.PreciosProducto.Add(n);
        auditoria.Registrar("ABRIR_VIGENCIA", "PrecioProducto", n.Id);
        return n;
    });
    public Task<PrecioProducto> Editar(Guid id, PrecioPeticion p) => unidad.Ejecutar(async () =>
    {
        Validar(p);
        var x = await db.PreciosProducto.FindAsync(id) ?? throw new ReglaException("NO_ENCONTRADO", "Vigencia no encontrada.", 404).ConDetalle("Id", null, "Vigencia del producto seleccionado");
        var ahora = reloj.GetUtcNow().UtcDateTime;
        if (x.VigenteDesde <= ahora)
            throw ReglaException.EnCampo("PRECIO_YA_RIGE",
                $"Este precio rige desde el {HoraBolivia.Local(x.VigenteDesde):dd/MM/yyyy HH:mm} y ya lo vieron los clientes. Abre un precio nuevo: rige desde que lo guardas.",
                "VigenteDesde", null, 409);
        var inicio = Consultas.Utc(p.VigenteDesde);
        if (inicio < ahora)
            inicio = ahora;
        if (x.VigenteHasta <= inicio)
            throw new ReglaException("FECHAS_INVALIDAS", "El inicio debe preceder al fin.", 400).ConDetalle("VigenteDesde", p.VigenteDesde, "Vigencia del producto seleccionado");
        if (await db.PreciosProducto.Vigentes().AnyAsync(y => y.ProductoId == x.ProductoId
            && y.Id != id
            && (x.VigenteHasta == null || y.VigenteDesde < x.VigenteHasta)
            && (y.VigenteHasta == null || y.VigenteHasta > inicio)))
            throw new ReglaException("VIGENCIA_SUPERPUESTA", "La vigencia se cruza con otra.").ConDetalle("VigenteDesde", p.VigenteDesde, "Vigencia del producto seleccionado");
        x.CostoReferencia = p.CostoReferencia;
        x.PrecioVenta = p.PrecioVenta;
        x.VigenteDesde = inicio;
        auditoria.Registrar("CORREGIR_VIGENCIA", "PrecioProducto", id);
        return x;
    });
    public Task<bool> Finalizar(Guid id, DateTime fin) => unidad.Ejecutar(async () =>
    {
        var x = await db.PreciosProducto.FindAsync(id) ?? throw new ReglaException("NO_ENCONTRADO", "Vigencia no encontrada.", 404).ConDetalle("Id", null, "Vigencia del producto seleccionado");
        fin = Consultas.Utc(fin);
        var ahora = reloj.GetUtcNow().UtcDateTime;
        if (fin < ahora)
            fin = ahora;
        if (x.VigenteHasta is not null || fin <= x.VigenteDesde)
            throw new ReglaException("FECHAS_INVALIDAS", "Finaliza una vigencia abierta después de su inicio.", 400).ConDetalle("VigenteHasta", null, "Vigencia del producto seleccionado");
        x.VigenteHasta = fin;
        auditoria.Registrar("FINALIZAR_VIGENCIA", "PrecioProducto", id);
        return true;
    });
    private static void Validar(PrecioPeticion p)
    {
        if (p.CostoReferencia != Consultas.Dinero(p.CostoReferencia))
            throw new ReglaException("DECIMALES_INVALIDOS", "El costo de referencia admite hasta dos decimales. Corrige el importe.", 400).ConDetalle("CostoReferencia", p.CostoReferencia, "Vigencia del producto seleccionado");
        if (p.PrecioVenta != Consultas.Dinero(p.PrecioVenta))
            throw new ReglaException("DECIMALES_INVALIDOS", "Los importes admiten dos decimales.", 400).ConDetalle("PrecioVenta", p.PrecioVenta, "Vigencia del producto seleccionado");
        if (p.VigenteDesde == default)
            throw new ReglaException("FECHA_REQUERIDA", "Indica el inicio de vigencia.", 400).ConDetalle("VigenteDesde", p.VigenteDesde, "Vigencia del producto seleccionado");
        if (p.PrecioVenta <= p.CostoReferencia && !p.ConfirmarMargenNoPositivo)
            throw new ReglaException("CONFIRMAR_MARGEN", "El precio no supera el costo. Confirma expresamente para guardar.").ConDetalle("ConfirmarMargenNoPositivo", p.ConfirmarMargenNoPositivo, "Vigencia del producto seleccionado");
    }
    /// <summary>
    /// Precio: una vigencia que todavía no empezó se borra (y la anterior vuelve a quedar abierta); una que ya rigió va a la
    /// papelera, porque las cotizaciones y los márgenes de esas fechas la usaron. La vigencia actual no se elimina:
    /// el producto se quedaría sin precio.
    /// </summary>
    public Task<EliminacionRespuesta> Eliminar(Guid id, string? motivo) => unidad.Ejecutar(async () =>
    {
        var x = await db.PreciosProducto.Include(p => p.Producto).SingleOrDefaultAsync(p => p.Id == id)
            ?? throw new ReglaException("NO_ENCONTRADO", "Vigencia no encontrada.", 404);
        var ahora = DateTime.UtcNow;
        if (x.EliminadoEn is null && x.VigenteDesde <= ahora && (x.VigenteHasta is null || x.VigenteHasta > ahora))
            throw new ReglaException("PRECIO_VIGENTE_UNICO",
                $"Es el precio vigente de «{x.Producto.Nombre}» (Bs {x.PrecioVenta:0.00} desde {x.VigenteDesde.AddHours(-4):dd/MM/yyyy HH:mm}). Abre una vigencia nueva o finalízala antes de eliminarla.",
                409, new { campo = "id", valor = x.PrecioVenta.ToString("0.00"), motivo = "Vigencia actual" });
        if (x.VigenteDesde > ahora && x.EliminadoEn is null)
        {
            // La vigencia anterior se cerró en el inicio de esta; al borrarla, la anterior vuelve a quedar abierta.
            var anterior = await db.PreciosProducto.Vigentes()
                .Where(p => p.ProductoId == x.ProductoId && p.Id != id && p.VigenteHasta == x.VigenteDesde).SingleOrDefaultAsync();
            if (anterior is not null && x.VigenteHasta is null)
                anterior.VigenteHasta = null;
        }
        return eliminacion.Eliminar(x, "PrecioProducto", id, motivo,
            ServicioEliminacion.Vinculos((x.VigenteDesde <= ahora, "vigencia ya aplicada")));
    });
}
