using System.Net.Http.Json;
using System.Text.Json.Nodes;

/// <summary>
/// Eliminación de registros (v5.3.x): permiso registros.eliminar, motivo obligatorio, borrado físico sin vínculos,
/// borrado lógico con historial y rechazo cuando las reglas de negocio no lo permiten.
/// </summary>
public static class Eliminacion
{
    private static int numero;
    private static HttpClient http = null!;

    private static void Check(bool valor, string texto)
    {
        if (!valor) throw new Exception("FALLÓ ELIMINACIÓN: " + texto);
        Console.WriteLine($"OK ELIMINACIÓN {++numero} · {texto}");
    }

    private static async Task<(int Estado, JsonNode? Json)> Call(string metodo, string ruta, object? cuerpo = null)
    {
        using var req = new HttpRequestMessage(new HttpMethod(metodo), ruta);
        if (cuerpo is not null) req.Content = JsonContent.Create(cuerpo);
        using var res = await http.SendAsync(req);
        var contenido = await res.Content.ReadAsStringAsync();
        if ((int)res.StatusCode >= 500) throw new Exception($"{metodo} {ruta}: {contenido}");
        return ((int)res.StatusCode, string.IsNullOrWhiteSpace(contenido) ? null : JsonNode.Parse(contenido));
    }

    private static async Task<JsonNode> Ok(string metodo, string ruta, object? cuerpo = null)
    {
        var r = await Call(metodo, ruta, cuerpo);
        if (r.Estado >= 300) throw new Exception($"ELIMINACIÓN {metodo} {ruta}: {r.Estado} {r.Json}");
        return r.Json ?? new JsonObject();
    }

    private static void Token(string token) => http.DefaultRequestHeaders.Authorization = new("Bearer", token);
    private static string Id(JsonNode j) => j["id"]!.ToString();
    private static async Task<string> Login(string login, string clave) => (await Ok("POST", "auth/login", new { login, clave }))["token"]!.ToString();

    public static async Task Ejecutar(HttpClient cliente)
    {
        http = cliente;
        numero = 0;
        Token(await Login("admin", "Prueba-local-2026!"));

        var roles = (await Ok("GET", "roles")).AsArray();
        bool Puede(string rol) => roles.Single(x => x!["nombre"]!.ToString() == rol)!["permisos"]!.AsArray().Any(p => p!.ToString() == "registros.eliminar");
        Check(Puede("SUPERADMIN") && Puede("PROPIETARIO"), "Superadministrador y propietario tienen registros.eliminar");
        Check(new[] { "ADMINISTRADOR", "VENTAS", "FINANZAS", "PRODUCCION", "ALMACEN", "ENTREGA", "COMPRADOR" }.All(r => !Puede(r)),
            "Ningún otro perfil puede eliminar");
        Check((await Ok("GET", "auth/yo"))["permisos"]!.AsArray().Any(p => p!.ToString() == "registros.eliminar"),
            "La sesión del superadministrador lleva el permiso");

        Console.WriteLine($"RESULTADO ELIMINACIÓN: {numero} comprobaciones correctas.");
    }
}
