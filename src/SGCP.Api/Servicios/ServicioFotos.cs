using Microsoft.EntityFrameworkCore;
using SGCP.Api.Comun;
using SGCP.Api.Datos;
using SGCP.Api.Dominio.Entidades;
using SGCP.Api.Seguridad;
namespace SGCP.Api.Servicios;

public record FotoRespuesta(Guid Id, int Orden, string Tipo, int Tamano);

/// <summary>
/// Sprint 6 · Fotos del producto. Hasta <see cref="Maximo"/> por producto, de hasta <see cref="TamanoMaximo"/> bytes cada una.
/// El tipo se decide por la firma del archivo (JPEG, PNG o WebP); cualquier otra cosa se rechaza aunque diga ser imagen.
/// </summary>
public class ServicioFotos(SgcpContext db, UnidadTrabajo unidad, ServicioAuditoria auditoria, ActorActual actor, TimeProvider reloj)
{
    public const int Maximo = 6;
    public const int TamanoMaximo = 3 * 1024 * 1024;

    /// <summary>Tipo de imagen según sus primeros bytes, o null si no es JPEG, PNG ni WebP.</summary>
    public static string? TipoDe(ReadOnlySpan<byte> d)
    {
        if (d.Length >= 3 && d[0] == 0xFF && d[1] == 0xD8 && d[2] == 0xFF)
            return "image/jpeg";
        if (d.Length >= 8 && d[..8].SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }))
            return "image/png";
        if (d.Length >= 12 && d[..4].SequenceEqual("RIFF"u8) && d[8..12].SequenceEqual("WEBP"u8))
            return "image/webp";
        return null;
    }

    public async Task<IReadOnlyList<FotoRespuesta>> Listar(Guid productoId) =>
        await db.FotosProducto.AsNoTracking().Where(x => x.ProductoId == productoId).OrderBy(x => x.Orden).ThenBy(x => x.SubidaEn)
            .Select(x => new FotoRespuesta(x.Id, x.Orden, x.Tipo, x.Tamano)).ToListAsync();

    /// <summary>Sube una foto. <paramref name="clave"/> la pone la app al tomarla sin señal: si la subida se repite, responde la misma foto.</summary>
    public Task<FotoRespuesta> Subir(Guid productoId, byte[] datos, Guid? clave = null) => unidad.Ejecutar(async () =>
    {
        if (clave is Guid k && k != Guid.Empty && await db.FotosProducto.AsNoTracking().SingleOrDefaultAsync(x => x.ClaveUnica == k) is { } repetida)
        {
            if (repetida.ProductoId != productoId)
                throw new ReglaException("CLAVE_REUTILIZADA", "Esa clave ya corresponde a la foto de otro producto.", 409);
            return new FotoRespuesta(repetida.Id, repetida.Orden, repetida.Tipo, repetida.Tamano);
        }
        var producto = await db.Productos.FindAsync(productoId) ?? throw new ReglaException("NO_ENCONTRADO", "Producto no encontrado.", 404).ConDetalle("ProductoId", null, "Producto seleccionado");
        Validar.NoEliminado(producto, $"El producto «{producto.Nombre}»", "id");
        if (datos.Length == 0)
            throw new ReglaException("FOTO_VACIA", "Elige una foto.").ConDetalle("Archivo", null, producto.Nombre);
        if (datos.Length > TamanoMaximo)
            throw new ReglaException("FOTO_GRANDE", "La foto pesa más de 3 MB. Súbela desde la ficha del producto, que la reduce sola.").ConDetalle("Archivo", datos.Length, producto.Nombre);
        var tipo = TipoDe(datos) ?? throw new ReglaException("FOTO_INVALIDA", "El archivo no es una foto: sube una imagen JPG, PNG o WebP.").ConDetalle("Archivo", null, producto.Nombre);
        var ordenes = await db.FotosProducto.Where(x => x.ProductoId == productoId).Select(x => x.Orden).ToListAsync();
        if (ordenes.Count >= Maximo)
            throw new ReglaException("FOTOS_COMPLETAS", $"El producto ya tiene {Maximo} fotos. Quita una para subir otra.").ConDetalle("Archivo", null, producto.Nombre);
        var foto = new FotoProducto
        {
            ProductoId = productoId, Orden = ordenes.Count == 0 ? 0 : ordenes.Max() + 1, Tipo = tipo, Datos = datos, Tamano = datos.Length,
            SubidaEn = reloj.GetUtcNow().UtcDateTime, SubidaPorId = actor.Id, ClaveUnica = clave is Guid c && c != Guid.Empty ? c : null
        };
        db.FotosProducto.Add(foto);
        auditoria.Registrar("SUBIR_FOTO", "Producto", productoId);
        return new FotoRespuesta(foto.Id, foto.Orden, foto.Tipo, foto.Tamano);
    });

    public Task<bool> Eliminar(Guid productoId, Guid fotoId) => unidad.Ejecutar(async () =>
    {
        var foto = await db.FotosProducto.SingleOrDefaultAsync(x => x.Id == fotoId && x.ProductoId == productoId)
            ?? throw new ReglaException("NO_ENCONTRADO", "Esa foto ya no está.", 404);
        db.FotosProducto.Remove(foto);
        auditoria.Registrar("QUITAR_FOTO", "Producto", productoId);
        return true;
    });

    /// <summary>Nuevo orden de las fotos: la primera es la portada. Los identificadores que falten conservan su orden detrás.</summary>
    /// <remarks>Sprint 6: con <paramref name="portadaBase"/> (la portada que vio la app sin señal), si otra persona ya puso otra
    /// portada distinta de la que se quiere poner, se rechaza con PORTADA_CAMBIADA para que el dueño elija.</remarks>
    public Task<bool> Ordenar(Guid productoId, IReadOnlyList<Guid> ids, Guid? portadaBase = null) => unidad.Ejecutar(async () =>
    {
        var fotos = await db.FotosProducto.Where(x => x.ProductoId == productoId).OrderBy(x => x.Orden).ThenBy(x => x.SubidaEn).ToListAsync();
        var actual = fotos.FirstOrDefault();
        if (portadaBase is Guid vista && actual is not null && actual.Id != vista && ids.Count > 0 && actual.Id != ids[0])
        {
            var quien = await db.Usuarios.Where(x => x.Id == actual.SubidaPorId).Select(x => x.Nombre).SingleOrDefaultAsync();
            throw new ReglaException("PORTADA_CAMBIADA", "Mientras no tenías señal cambiaron la foto de portada. Mira la actual y elige cuál queda.", 409,
                new { campo = "portadaBase", valor = actual.Id, motivo = "La portada cambió", portadaActual = actual.Id, subidaPor = quien });
        }
        if (ids.Any(id => fotos.All(f => f.Id != id)))
            throw new ReglaException("NO_ENCONTRADO", "Una de las fotos ya no está. Recarga la ficha.", 404);
        var orden = ids.Distinct().Select(id => fotos.Single(f => f.Id == id)).Concat(fotos.Where(f => !ids.Contains(f.Id))).ToList();
        for (var i = 0; i < orden.Count; i++)
            orden[i].Orden = i;
        auditoria.Registrar("ORDENAR_FOTOS", "Producto", productoId);
        return true;
    });
}
