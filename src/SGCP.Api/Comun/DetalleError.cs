using System.Globalization;
using System.Text.RegularExpressions;
using System.Text.Json.Serialization;

namespace SGCP.Api.Comun;

public record DetalleError(string Campo, [property: JsonIgnore(Condition = JsonIgnoreCondition.Never)] string? Valor, string Motivo)
{
    public static string NormalizarCampo(string campo) => Regex.Replace(campo.Trim().TrimStart('$', '.'), @"^(p|peticion|modelo)\.", "", RegexOptions.IgnoreCase);

    public static string Etiqueta(string campo)
    {
        var nombre = Regex.Replace(NormalizarCampo(campo), @"\[\d+\]", "").Split('.').Last();
        if (nombre.Length > 0) nombre = char.ToUpperInvariant(nombre[0]) + nombre[1..];
        return nombre switch
        {
            "IdentificacionFiscal" => "Documento (CI/NIT)", "ProductoId" => "Producto", "ClienteId" => "Cliente",
            "VigenteHasta" => "Vigente hasta", "VigenteDesde" => "Vigente desde", "FechaComprometida" => "Fecha comprometida",
            "ClasificacionProductoId" => "Clasificación", "PrecioVenta" => "Precio de venta", "CostoReferencia" => "Costo de referencia",
            "PedidoId" => "Pedido", "LoteId" => "Lote", "CargoId" => "Cargo", "EntregaId" => "Entrega", "Codigo" => "Código",
            "Id" => "Registro seleccionado", "CotizacionId" => "Cotización", "AnimalId" => "Animal", "TransporteId" => "Transporte", "RutaId" => "Ruta",
            "ExistenciaId" => "Existencia", "DetallePedidoId" => "Producto del pedido", "PesajeId" => "Pesaje", "CondicionId" => "Condición de pago",
            "ResponsableId" => "Responsable", "UnidadVenta" => "Unidad de venta", "" => "Formulario",
            _ => Regex.Replace(nombre, "(?<=[a-záéíóúñ])([A-ZÁÉÍÓÚÑ])", " $1")
        };
    }

    /// <summary>
    /// Sprint 6 · Los mensajes por defecto de ASP.NET llegan en inglés («The Detalles field is required.»). Se traducen aquí, para
    /// cualquier petición, con el nombre del campo como lo ve la persona.
    /// </summary>
    public static string Traducir(string campo, string mensaje)
    {
        if (string.IsNullOrWhiteSpace(mensaje))
            return "El valor no tiene el formato esperado. Corrígelo y vuelve a guardar.";
        var e = $"«{Etiqueta(campo)}»";
        Match m;
        if (Regex.IsMatch(mensaje, @"^The .+ field is required\.?$"))
            return Regex.IsMatch(campo, @"Detalles|Lineas|Items|Productos$") ? "Agrega al menos un producto." : $"Completa {e}.";
        if ((m = Regex.Match(mensaje, @"maximum length of '(\d+)'")).Success)
            return $"{e} admite hasta {m.Groups[1].Value} caracteres.";
        if ((m = Regex.Match(mensaje, @"minimum length of '(\d+)'")).Success)
            return $"{e} necesita al menos {m.Groups[1].Value} caracteres.";
        if ((m = Regex.Match(mensaje, @"must be between (\S+) and (\S+)\.?$")).Success)
            return $"{e} va de {m.Groups[1].Value} a {m.Groups[2].Value.TrimEnd('.')}.";
        if (Regex.IsMatch(mensaje, @"regular expression"))
            return $"{e} no tiene un valor permitido.";
        if (Regex.IsMatch(mensaje, @"not a valid e-mail"))
            return $"{e} no es un correo válido.";
        if (Regex.IsMatch(mensaje, @"non-empty request body is required|A non-empty request body"))
            return "Faltan los datos del formulario.";
        // Conversión de JSON o valor que no se pudo leer: también en inglés.
        if (Regex.IsMatch(mensaje, @"^(The |'|A value|The JSON|Could not|Unexpected)|is invalid|could not be converted|is not valid", RegexOptions.IgnoreCase))
            return $"{e} no tiene el formato esperado. Corrígelo y vuelve a guardar.";
        return mensaje;
    }

    public static string? ValorSeguro(string campo, object? valor)
    {
        if (Regex.IsMatch(campo, "clave|password|token|secreto", RegexOptions.IgnoreCase)) return null;
        var texto = Convert.ToString(valor, CultureInfo.InvariantCulture);
        return texto is { Length: > 160 } ? texto[..160] : texto;
    }
}
