using SGCP.Api.Dominio;
using System.Runtime.CompilerServices;
namespace SGCP.Api.Comun;

public static class Validar
{
    public static void Cantidad(decimal valor, [CallerArgumentExpression(nameof(valor))] string campo = "Cantidad")
    {
        if (valor <= 0 || valor > 999999999m || decimal.Round(valor, 3) != valor)
            throw ReglaException.EnCampo("CANTIDAD_INVALIDA", "Indica una cantidad positiva con hasta tres decimales.", Campo(campo, "Cantidad"), valor);
    }
    public static void Dinero(decimal valor, [CallerArgumentExpression(nameof(valor))] string campo = "Importe")
    {
        if (valor <= 0 || valor > 9999999999.99m || decimal.Round(valor, 2) != valor)
            throw ReglaException.EnCampo("IMPORTE_INVALIDO", "Indica un importe positivo con hasta dos decimales.", Campo(campo, "Importe"), valor);
    }
    public static DateTime FechaReal(DateTime fecha, [CallerArgumentExpression(nameof(fecha))] string campo = "Fecha")
    {
        if (fecha.Kind != DateTimeKind.Utc || fecha < new DateTime(2020, 1, 1) || fecha > DateTime.UtcNow.AddMinutes(5))
            throw ReglaException.EnCampo("FECHA_INVALIDA", "Envía la fecha real UTC, sin fechas futuras.", Campo(campo, "Fecha"), fecha);
        return fecha;
    }
    public static void Previstas(DateTime inicio, DateTime fin, [CallerArgumentExpression(nameof(inicio))] string campoInicio = "InicioPrevisto", [CallerArgumentExpression(nameof(fin))] string campoFin = "FinPrevisto")
    {
        if (inicio.Kind != DateTimeKind.Utc || fin.Kind != DateTimeKind.Utc || inicio.Year < 2020 || fin <= inicio)
            throw new ReglaException("FECHAS_INVALIDAS", "Revisa el inicio y el fin previstos: usa fechas UTC y un fin posterior al inicio.", 400,
                new DetalleError(Campo(campoInicio, "InicioPrevisto"), inicio.ToString("O"), "Indica una fecha inicial válida."),
                new DetalleError(Campo(campoFin, "FinPrevisto"), fin.ToString("O"), "El fin debe ser posterior al inicio."));
    }
    public static void Motivo(string? motivo, [CallerArgumentExpression(nameof(motivo))] string campo = "Motivo")
    {
        if (string.IsNullOrWhiteSpace(motivo) || motivo.Length > 1000)
            throw ReglaException.EnCampo("MOTIVO_REQUERIDO", "Escribe el motivo (hasta 1000 caracteres).", Campo(campo, "Motivo"));
    }

    private static string Campo(string expresion, string defecto)
    {
        expresion = expresion.Replace(".Value", "");
        var campo = expresion.Length > 0 && char.IsUpper(expresion[0]) ? expresion
            : expresion.Contains('.') ? expresion[(expresion.IndexOf('.') + 1)..] : defecto;
        return campo.Length > 0 && campo.All(x => char.IsLetterOrDigit(x) || x is '.' or '[' or ']') ? campo : defecto;
    }
    /// <summary>
    /// Una operación nueva no puede usar un registro de la papelera (un producto eliminado en una cotización, un cliente
    /// eliminado en un pedido…). Responde REGISTRO_ELIMINADO con el nombre del registro y cómo seguir.
    /// </summary>
    public static void NoEliminado(IEliminable? registro, string descripcion, string campo)
    {
        if (registro?.EliminadoEn is not null)
            throw new ReglaException("REGISTRO_ELIMINADO",
                $"{descripcion} está en la papelera. Restáuralo desde la papelera o elige otro.", 409,
                new { campo, valor = descripcion, motivo = "Eliminado" });
    }
}
