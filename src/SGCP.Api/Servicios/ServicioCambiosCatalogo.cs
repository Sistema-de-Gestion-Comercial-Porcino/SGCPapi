using System.Globalization;
using Microsoft.EntityFrameworkCore;
using SGCP.Api.Comun;
using SGCP.Api.Contratos.Peticiones;
using SGCP.Api.Datos;
using SGCP.Api.Dominio.Entidades;
using SGCP.Api.Seguridad;
namespace SGCP.Api.Servicios;

/// <summary>Un campo que dos personas cambiaron distinto: lo que había, lo que puso quien sube y lo que hay ahora.</summary>
public record ConflictoCatalogo(string Campo, string Etiqueta, string? Antes, string? Tuyo, string? Actual);

/// <summary>
/// Respuesta a un cambio hecho sin señal. Estado: APLICADO, YA_APLICADO (el envío se repitió), CONFLICTO (alguien cambió lo
/// mismo mientras tanto; no se aplicó nada) o CONFIRMAR (esperó más de 12 horas; la app pregunta si sigue valiendo).
/// </summary>
public record CambioCatalogoRespuesta(Guid ClaveUnica, string Estado, Guid ProductoId, int Version, string Mensaje,
    IReadOnlyList<ConflictoCatalogo> Conflictos, string? CambiadoPor, DateTime? CambiadoEn, DateTime? RigeDesde);

/// <summary>
/// Sprint 6 · Aplica los cambios del catálogo que el dueño hizo en la app sin señal.
/// <list type="bullet">
/// <item>Cada cambio se aplica una sola vez (su clave única queda en <see cref="CambioCatalogo"/>).</item>
/// <item>Un precio rige desde que llega, nunca desde que se escribió (lo hace <see cref="ServicioPrecios.Abrir"/>).</item>
/// <item>Si otra persona cambió el mismo campo mientras tanto, no se pisa: se responde CONFLICTO con los tres valores y
/// quién lo cambió. Los campos que solo cambió uno se juntan solos.</item>
/// <item>Si el cambio esperó más de <see cref="Plazo"/> (medido con el reloj del teléfono, para que un reloj mal puesto no
/// cambie la cuenta), se pide confirmar que sigue valiendo.</item>
/// </list>
/// </summary>
public class ServicioCambiosCatalogo(SgcpContext db, UnidadTrabajo unidad, ServicioCatalogo catalogo, ServicioPrecios precios,
    ServicioAuditoria auditoria, ActorActual actor, TimeProvider reloj)
{
    public static readonly TimeSpan Plazo = TimeSpan.FromHours(12);
    private static readonly CultureInfo Bo = CultureInfo.GetCultureInfo("es-BO");

    public Task<CambioCatalogoRespuesta> Aplicar(CambioCatalogoPeticion p) => unidad.Ejecutar(async () =>
    {
        if (p.ClaveUnica == Guid.Empty)
            throw ReglaException.EnCampo("CLAVE_REQUERIDA", "Falta la clave del cambio. Actualiza la app.", "ClaveUnica");
        if (p.ProductoId == Guid.Empty)
            throw ReglaException.EnCampo("PRODUCTO_REQUERIDO", "Falta el producto del cambio. Actualiza la app.", "ProductoId");
        var previo = await db.CambiosCatalogo.FindAsync(p.ClaveUnica);
        if (previo is not null)
        {
            if (previo.ProductoId != p.ProductoId || previo.Tipo != p.Tipo)
                throw new ReglaException("CLAVE_REUTILIZADA", "Esa clave ya corresponde a otro cambio. Conserva el cambio original.", 409);
            var version = await db.Productos.Where(x => x.Id == p.ProductoId).Select(x => x.Version).SingleAsync();
            return Respuesta(p, "YA_APLICADO", version, "Ya se había subido: " + previo.Resumen);
        }
        if (p.EnviadoEn - p.EscritoEn > Plazo && !p.SigueValiendo)
        {
            var horas = (int)(p.EnviadoEn - p.EscritoEn).TotalHours;
            var version = await db.Productos.Where(x => x.Id == p.ProductoId).Select(x => (int?)x.Version).SingleOrDefaultAsync() ?? 0;
            return Respuesta(p, "CONFIRMAR", version,
                $"Esto lo escribiste hace {horas} horas, el {HoraBolivia.Local(Consultas.Utc(p.EscritoEn)):dd/MM 'a las' HH:mm}. ¿Sigue valiendo?");
        }
        return p.Tipo switch
        {
            "CREAR" => await Crear(p),
            "EDITAR" => await Editar(p),
            _ => await Precio(p)
        };
    });

    private async Task<CambioCatalogoRespuesta> Crear(CambioCatalogoPeticion p)
    {
        var d = p.Despues ?? throw ReglaException.EnCampo("DATOS_REQUERIDOS", "Completa los datos del producto nuevo.", "Despues");
        if (await db.Productos.AnyAsync(x => x.Id == p.ProductoId))
            throw new ReglaException("CLAVE_REUTILIZADA", "Ese producto ya existe con otra clave. Conserva el cambio original.", 409);
        if (string.IsNullOrWhiteSpace(d.Codigo) || string.IsNullOrWhiteSpace(d.Nombre) || string.IsNullOrWhiteSpace(d.Presentacion)
            || string.IsNullOrWhiteSpace(d.UnidadVenta) || d.ClasificacionProductoId is null)
            throw ReglaException.EnCampo("DATOS_REQUERIDOS", "Completa código, nombre, presentación, unidad y tipo de carne del producto nuevo.", "Despues");
        if (p.PrecioVenta is not null)
            PuedePrecios();
        var producto = await catalogo.Producto(null, new ProductoPeticion(d.Codigo, d.Nombre, d.Presentacion, d.UnidadVenta,
            d.Descripcion ?? "", d.ClasificacionProductoId.Value), p.ProductoId);
        var resumen = $"Producto nuevo «{producto.Nombre}»";
        DateTime? rige = null;
        if (p.PrecioVenta is decimal venta)
        {
            var costo = p.CostoReferencia ?? throw ReglaException.EnCampo("COSTO_REQUERIDO", "Indica el costo de referencia del producto nuevo.", "CostoReferencia");
            var precio = await precios.Abrir(producto.Id, new PrecioPeticion(costo, venta, p.RigeDesde ?? reloj.GetUtcNow().UtcDateTime, p.ConfirmarMargenNoPositivo), p.EscritoEn);
            rige = precio.VigenteDesde;
            resumen += $" a Bs {Bs(venta)}";
        }
        Registrar(p, resumen);
        return Respuesta(p, "APLICADO", producto.Version, resumen + ".", rige: rige);
    }

    private async Task<CambioCatalogoRespuesta> Editar(CambioCatalogoPeticion p)
    {
        var c = await Producto(p);
        var antes = p.Antes ?? new CamposProducto();
        var tuyo = p.Despues ?? throw ReglaException.EnCampo("DATOS_REQUERIDOS", "No hay cambios que subir.", "Despues");
        var campos = new (string Campo, string Etiqueta, string? Antes, string? Tuyo, string? Actual)[]
        {
            ("Codigo", "Código", antes.Codigo?.Trim().ToUpperInvariant(), tuyo.Codigo?.Trim().ToUpperInvariant(), c.Codigo),
            ("Nombre", "Nombre", antes.Nombre?.Trim(), tuyo.Nombre?.Trim(), c.Nombre),
            ("Presentacion", "Presentación", antes.Presentacion?.Trim(), tuyo.Presentacion?.Trim(), c.Presentacion),
            ("UnidadVenta", "Unidad", antes.UnidadVenta, tuyo.UnidadVenta, c.UnidadVenta),
            ("Descripcion", "Descripción", antes.Descripcion ?? (tuyo.Descripcion is null ? null : ""), tuyo.Descripcion, c.Descripcion),
            ("ClasificacionProductoId", "Tipo de carne", antes.ClasificacionProductoId?.ToString(), tuyo.ClasificacionProductoId?.ToString(), c.ClasificacionProductoId.ToString())
        };
        var tocados = campos.Where(x => x.Tuyo is not null && x.Tuyo != x.Actual).ToList();
        var conflictos = tocados.Where(x => x.Antes != x.Actual)
            .Select(x => new ConflictoCatalogo(x.Campo, x.Etiqueta, x.Antes, x.Tuyo, x.Actual)).ToList();
        if (conflictos.Count > 0)
        {
            // Solo se guarda quién hizo el último cambio del producto: si fue quien sube, no se sabe quién tocó ese campo.
            var (quien, cuando) = c.ModificadoPorId == actor.Id ? (null, null) : await Autor(c.ModificadoPorId, c.ModificadoEn);
            var que = string.Join(", ", conflictos.Select(x => x.Etiqueta.ToLowerInvariant()));
            return Respuesta(p, "CONFLICTO", c.Version,
                $"Mientras no tenías señal, {(quien is null ? $"cambiaron {que}" : $"{quien} cambió {que}")} de «{c.Nombre}». Elige qué queda.",
                conflictos, quien, cuando);
        }
        string Valor(string campo) => tocados.FirstOrDefault(x => x.Campo == campo).Tuyo ?? campos.Single(x => x.Campo == campo).Actual!;
        if (tocados.Count > 0)
            await catalogo.Producto(c.Id, new ProductoPeticion(Valor("Codigo"), Valor("Nombre"), Valor("Presentacion"), Valor("UnidadVenta"),
                Valor("Descripcion"), Guid.Parse(Valor("ClasificacionProductoId")), c.StockMinimo));
        var resumen = tocados.Count == 0 ? $"«{c.Nombre}» ya estaba así"
            : $"«{c.Nombre}»: " + string.Join("; ", tocados.Select(x => x.Campo == "Descripcion" ? "descripción cambiada" : $"{x.Etiqueta.ToLowerInvariant()} {x.Actual} → {x.Tuyo}"));
        Registrar(p, resumen);
        return Respuesta(p, "APLICADO", c.Version, resumen + ".");
    }

    private async Task<CambioCatalogoRespuesta> Precio(CambioCatalogoPeticion p)
    {
        PuedePrecios();
        var c = await Producto(p);
        var venta = p.PrecioVenta ?? throw ReglaException.EnCampo("PRECIO_REQUERIDO", "Indica el precio de venta.", "PrecioVenta");
        // El último precio abierto, aunque esté programado para más adelante: es el que reemplazaría este cambio.
        var ultimo = await db.PreciosProducto.Vigentes().Where(x => x.ProductoId == c.Id).OrderByDescending(x => x.VigenteDesde).FirstOrDefaultAsync();
        if (ultimo?.PrecioVenta != p.PrecioAntes)
        {
            if (ultimo?.PrecioVenta == venta && (p.CostoReferencia is null || p.CostoReferencia == ultimo.CostoReferencia))
            {
                var igual = $"«{c.Nombre}» ya tenía el precio Bs {Bs(venta)}";
                Registrar(p, igual);
                return Respuesta(p, "APLICADO", c.Version, igual + ".", rige: ultimo.VigenteDesde);
            }
            var (quien, cuando) = await Autor(ultimo?.RegistradoPorId, ultimo?.RegistradoEn ?? ultimo?.VigenteDesde);
            var programado = ultimo?.VigenteDesde > reloj.GetUtcNow().UtcDateTime
                ? $" (programado desde el {HoraBolivia.Local(ultimo.VigenteDesde):dd/MM HH:mm})" : "";
            return Respuesta(p, "CONFLICTO", c.Version,
                $"Mientras no tenías señal, {quien ?? "otra persona"} puso «{c.Nombre}» a Bs {Bs(ultimo?.PrecioVenta)}{programado}. Tú pusiste Bs {Bs(venta)}. ¿Cuál queda?",
                [new ConflictoCatalogo("PrecioVenta", "Precio", Bs(p.PrecioAntes), Bs(venta), Bs(ultimo?.PrecioVenta))], quien, cuando);
        }
        var costo = p.CostoReferencia ?? ultimo?.CostoReferencia
            ?? throw ReglaException.EnCampo("COSTO_REQUERIDO", "Indica el costo de referencia: el producto todavía no tiene precio.", "CostoReferencia");
        var nuevo = await precios.Abrir(c.Id, new PrecioPeticion(costo, venta, p.RigeDesde ?? reloj.GetUtcNow().UtcDateTime, p.ConfirmarMargenNoPositivo), p.EscritoEn);
        var resumen = $"«{c.Nombre}»: precio {(ultimo is null ? "" : $"Bs {Bs(ultimo.PrecioVenta)} → ")}Bs {Bs(venta)}, rige desde {HoraBolivia.Local(nuevo.VigenteDesde):dd/MM HH:mm}";
        Registrar(p, resumen);
        return Respuesta(p, "APLICADO", c.Version, resumen + ".", rige: nuevo.VigenteDesde);
    }

    private async Task<Producto> Producto(CambioCatalogoPeticion p)
    {
        var c = await db.Productos.FindAsync(p.ProductoId)
            ?? throw new ReglaException("NO_ENCONTRADO", "Ese producto ya no existe en el catálogo.", 404).ConDetalle("ProductoId", null, "Producto del cambio");
        Validar.NoEliminado(c, $"El producto «{c.Nombre}»", "ProductoId");
        return c;
    }

    private void PuedePrecios()
    {
        if (!actor.Tiene("costos.administrar"))
            throw new ReglaException("SIN_PERMISO", "Tu perfil no cambia precios.", 403);
    }

    private async Task<(string? Quien, DateTime? Cuando)> Autor(Guid? usuario, DateTime? cuando) =>
        (usuario is Guid u ? await db.Usuarios.Where(x => x.Id == u).Select(x => x.Nombre).SingleOrDefaultAsync() : null, cuando);

    private void Registrar(CambioCatalogoPeticion p, string resumen)
    {
        db.CambiosCatalogo.Add(new CambioCatalogo
        {
            Id = p.ClaveUnica, ProductoId = p.ProductoId, Tipo = p.Tipo, AutorId = actor.Id,
            EscritoEn = Consultas.Utc(p.EscritoEn), RecibidoEn = reloj.GetUtcNow().UtcDateTime, Resumen = resumen.Length > 400 ? resumen[..400] : resumen
        });
        auditoria.Registrar("CAMBIO_SIN_SENAL", "Producto", p.ProductoId);
    }

    private static string Bs(decimal? v) => v is null ? "—" : v.Value.ToString("#,##0.00", Bo);

    private static CambioCatalogoRespuesta Respuesta(CambioCatalogoPeticion p, string estado, int version, string mensaje,
        IReadOnlyList<ConflictoCatalogo>? conflictos = null, string? quien = null, DateTime? cuando = null, DateTime? rige = null) =>
        new(p.ClaveUnica, estado, p.ProductoId, version, mensaje, conflictos ?? [], quien, cuando, rige);
}
