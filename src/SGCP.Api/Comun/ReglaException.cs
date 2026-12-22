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
        // Sprint 6: el registro solo se antepone cuando dice cuál es («Pedido PED-004», «Costilla de cerdo»). Los genéricos
        // («Vigencia del producto seleccionado», «Pedido seleccionado») no aportan nada y sonaban técnicos.
        var generico = string.IsNullOrWhiteSpace(registro) || System.Text.RegularExpressions.Regex.IsMatch(registro, @"seleccionad[oa]$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        var mensaje = acceso || generico ? Message : $"{registro}: {Message}";
        var etiqueta = DetalleError.Etiqueta(campo);
        if (Estado == 404) mensaje += " Actualiza la lista y vuelve a seleccionar el registro.";
        else if (!acceso && etiqueta is not ("Formulario" or "Registro seleccionado") && !System.Text.RegularExpressions.Regex.IsMatch(mensaje, "revisa|selecciona|elige|indica|registra|actualiza|corrige|contacta|confirma|anula|resuelve|solicita|inicia|crea|utiliza|usa |agrega|acuerda|espera|busca|desactiva|habilita|completa|ingresa|envía|envia|escribe|define|finaliza|prepara|activa|acota|asigna|edita|sube|quita|recarga|mira|abre|cobra|vuelve", System.Text.RegularExpressions.RegexOptions.IgnoreCase))
            mensaje += $" Revisa «{etiqueta}» y vuelve a intentarlo.";
        return new(Codigo, mensaje, Estado, new DetalleError(DetalleError.NormalizarCampo(campo), DetalleError.ValorSeguro(campo, valor), mensaje));
    }
}
