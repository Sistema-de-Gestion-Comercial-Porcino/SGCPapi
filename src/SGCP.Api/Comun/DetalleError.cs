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

    public static string? ValorSeguro(string campo, object? valor)
    {
        if (Regex.IsMatch(campo, "clave|password|token|secreto", RegexOptions.IgnoreCase)) return null;
        var texto = Convert.ToString(valor, CultureInfo.InvariantCulture);
        return texto is { Length: > 160 } ? texto[..160] : texto;
    }
}
