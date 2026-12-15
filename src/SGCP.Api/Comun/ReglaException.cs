namespace SGCP.Api.Comun;

public class ReglaException(string codigo, string mensaje, int estado = 409, params object[] detalles) : Exception(mensaje)
{
    public string Codigo { get; } = codigo;
    public int Estado { get; } = estado;
    public object[] Detalles { get; } = detalles;

    public static ReglaException EnCampo(string codigo, string mensaje, string campo, object? valor = null, int estado = 400) =>
        new(codigo, mensaje, estado, new DetalleError(DetalleError.NormalizarCampo(campo), DetalleError.ValorSeguro(campo, valor), mensaje));

    public ReglaException ConDetalle(string campo, object? valor = null, string? registro = null)
    {
        var acceso = Estado is 401 or 403;
        var mensaje = acceso || string.IsNullOrWhiteSpace(registro) ? Message : $"{registro}: {Message}";
        if (Estado == 404) mensaje += " Actualiza la lista y vuelve a seleccionar el registro.";
        else if (!acceso && !System.Text.RegularExpressions.Regex.IsMatch(mensaje, "revisa|selecciona|elige|indica|registra|actualiza|corrige|contacta|confirma|anula|resuelve|solicita|inicia|crea|utiliza|usa |agrega|acuerda|espera|busca|desactiva|habilita|completa|ingresa|envía|envia|escribe|define|finaliza|prepara|activa|acota|asigna|edita", System.Text.RegularExpressions.RegexOptions.IgnoreCase))
            mensaje += $" Revisa {DetalleError.Etiqueta(campo).ToLowerInvariant()} antes de volver a guardar.";
        return new(Codigo, mensaje, Estado, new DetalleError(DetalleError.NormalizarCampo(campo), DetalleError.ValorSeguro(campo, valor), mensaje));
    }
}
