using System.Net.Http.Json;
using System.Text.Json.Nodes;

/// <summary>
/// Desde S-E (v5.2.2) la entrada física elige una cámara de la lista. Los verificadores que antes escribían la ubicación
/// a mano piden aquí la cámara con ese nombre: la buscan y, si no existe, la crean (refrigeración, 0 a 4 °C, capacidad
/// amplia para no interferir con las pruebas). Usa el encabezado Authorization que ya tenga el cliente.
/// </summary>
public static class CamarasDePrueba
{
    public static async Task<string> Id(HttpClient http, string nombre)
    {
        var lista = await http.GetFromJsonAsync<JsonNode>("camaras?tamanoPagina=100&busqueda=" + Uri.EscapeDataString(nombre));
        var existente = lista?["elementos"]?.AsArray().FirstOrDefault(x => x!["nombre"]!.ToString() == nombre);
        if (existente is not null)
            return existente["id"]!.ToString();
        var codigo = "T" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        using var res = await http.PostAsJsonAsync("camaras", new { codigo, nombre, tipo = "REFRIGERACION", capacidadKg = 100000m, temperaturaMinima = 0m, temperaturaMaxima = 4m });
        var texto = await res.Content.ReadAsStringAsync();
        if (!res.IsSuccessStatusCode)
            throw new Exception($"FALLÓ CÁMARA DE PRUEBA «{nombre}»: {(int)res.StatusCode} {texto}");
        return JsonNode.Parse(texto)!["id"]!.ToString();
    }
}
