using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using SGCP.Api.Comun;

/// <summary>
/// Sprint 5 · Documentos comerciales sin valor fiscal (nota de venta, recibo y estado de cuenta).
/// Los casos de importe en letras no necesitan la API levantada: son los doce de la tabla 3 del enunciado.
/// </summary>
public static class NotasVenta
{
    private static int total;

    private static void Check(bool cumple, string nombre)
    {
        if (!cumple)
            throw new Exception("FALLÓ Notas de venta: " + nombre);
        Console.WriteLine("OK NV " + ++total + " · " + nombre);
    }

    public static async Task Ejecutar(HttpClient http)
    {
        ImporteEnLetrasCasos();

        var autorizacionOriginal = http.DefaultRequestHeaders.Authorization;
        try
        {
            using var login = await http.PostAsJsonAsync("auth/login", new { login = "admin", clave = "Prueba-local-2026!" });
            var acceso = await login.Content.ReadFromJsonAsync<JsonObject>();
            Check(login.IsSuccessStatusCode && acceso?["token"] is not null, "Se obtiene sesión autorizada para probar notas de venta");
            http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", acceso!["token"]!.GetValue<string>());

            // Integración HTTP: el listado requiere sesión, respeta paginación y valida rangos de fechas.
            using (var listado = await http.GetAsync("notas-venta?pagina=1&tamanoPagina=10"))
            {
                var json = await listado.Content.ReadAsStringAsync();
                Check(listado.IsSuccessStatusCode, $"El listado de notas de venta responde correctamente con sesión autorizada (HTTP {(int)listado.StatusCode}: {json})");
                Check(json.Contains("elementos", StringComparison.OrdinalIgnoreCase), "El listado devuelve la estructura paginada");
            }

            using (var rango = await http.GetAsync("notas-venta?desde=2026-12-20&hasta=2026-12-01"))
            {
                Check((int)rango.StatusCode == 400, "El listado rechaza un rango de fechas invertido");
            }

            using (var pagina = await http.GetAsync("notas-venta?pagina=1&tamanoPagina=10"))
            {
                Check(pagina.IsSuccessStatusCode, "El listado admite el tamaño mínimo permitido");
            }
        }
        finally
        {
            http.DefaultRequestHeaders.Authorization = autorizacionOriginal;
        }
    }

    private static void ImporteEnLetrasCasos()
    {
        var casos = new (decimal Importe, string Esperado)[]
        {
            (0.00m, "CERO 00/100 BOLIVIANOS"),
            (1.00m, "UN 00/100 BOLIVIANOS"),
            (21.00m, "VEINTIÚN 00/100 BOLIVIANOS"),
            (100.00m, "CIEN 00/100 BOLIVIANOS"),
            (101.00m, "CIENTO UN 00/100 BOLIVIANOS"),
            (114.00m, "CIENTO CATORCE 00/100 BOLIVIANOS"),
            (215.00m, "DOSCIENTOS QUINCE 00/100 BOLIVIANOS"),
            (1000.00m, "MIL 00/100 BOLIVIANOS"),
            (1500.50m, "MIL QUINIENTOS 50/100 BOLIVIANOS"),
            (21000.00m, "VEINTIÚN MIL 00/100 BOLIVIANOS"),
            (1000000.00m, "UN MILLÓN 00/100 BOLIVIANOS"),
            (2500000.75m, "DOS MILLONES QUINIENTOS MIL 75/100 BOLIVIANOS"),
        };
        foreach (var (importe, esperado) in casos)
            Check(ImporteEnLetras.Bolivianos(importe) == esperado, $"Importe en letras de {importe:0.00}: {esperado}");

        var lanzo = false;
        try { ImporteEnLetras.Bolivianos(-1m); }
        catch (ArgumentOutOfRangeException) { lanzo = true; }
        Check(lanzo, "Un importe negativo lanza ArgumentOutOfRangeException");
    }
}
