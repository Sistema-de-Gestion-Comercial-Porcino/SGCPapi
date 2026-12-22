using Microsoft.EntityFrameworkCore;
using SGCP.Api.Contratos.Respuestas;
using SGCP.Api.Dominio;
namespace SGCP.Api.Comun;

public static class Consultas
{
    /// <summary>Lista de identificadores separados por coma (<c>?ids=a,b,c</c>), para pedir solo los registros que una pantalla
    /// muestra en lugar de toda la tabla. Hasta 200; null si no se envió.</summary>
    public static Guid[]? Ids(string? ids) => string.IsNullOrWhiteSpace(ids) ? null
        : ids.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(x => Guid.TryParse(x, out var g) ? g : Guid.Empty).Where(x => x != Guid.Empty).Distinct().Take(200).ToArray();

    public static async Task<ResultadoPaginado<T>> Paginar<T>(this IQueryable<T> consulta, int pagina, int tamano)
    {
        if (pagina < 1 || pagina > 100000 || !new[] { 10, 20, 50, 100 }.Contains(tamano))
            throw new ReglaException("PAGINACION_INVALIDA", "Usa una página positiva y tamaño 10, 20, 50 o 100.", 400);
        var total = await consulta.CountAsync();
        return new(await consulta.Skip((pagina - 1) * tamano).Take(tamano).ToListAsync(),
                pagina,
                tamano,
                total,
                (int)Math.Ceiling((double)total / tamano));
    }
    /// <summary>
    /// Solo los registros que no están en la papelera. Se usa en los listados y al elegir un registro para una operación
    /// nueva. No es un filtro global de EF Core a propósito: un pedido viejo tiene que seguir cargando su producto
    /// eliminado con Include, y las consultas de historial no llaman a este método.
    /// </summary>
    public static IQueryable<T> Vigentes<T>(this IQueryable<T> consulta) where T : IEliminable => consulta.Where(x => x.EliminadoEn == null);
    /// <summary>Texto de búsqueda de un listado: sin espacios de más, hasta 100 caracteres; null si viene vacío.</summary>
    public static string? Texto(string? busqueda)
    {
        var t = busqueda?.Trim();
        return string.IsNullOrEmpty(t) ? null : t.Length > 100 ? t[..100] : t;
    }

    /// <summary>
    /// Rango de fechas de un listado en hora de Bolivia (ambos días incluidos), como inicio y fin en UTC.
    /// Rechaza un «desde» posterior al «hasta» con FILTRO_INVALIDO.
    /// </summary>
    public static (DateTime? Desde, DateTime? Hasta) Rango(DateOnly? desde, DateOnly? hasta)
    {
        if (desde.HasValue && hasta.HasValue && desde > hasta)
            throw new ReglaException("FILTRO_INVALIDO", "El rango de fechas no es válido.", 400).ConDetalle("Desde", desde, "Debe ser anterior o igual a Hasta.");
        return (desde.HasValue ? HoraBolivia.InicioUtc(desde.Value) : null, hasta.HasValue ? HoraBolivia.InicioUtc(hasta.Value.AddDays(1)) : null);
    }

    public static decimal Dinero(decimal valor) => decimal.Round(valor, 2, MidpointRounding.AwayFromZero);
    public static DateTime Utc(DateTime fecha) => fecha.Kind == DateTimeKind.Utc ? fecha : fecha.ToUniversalTime();
}
