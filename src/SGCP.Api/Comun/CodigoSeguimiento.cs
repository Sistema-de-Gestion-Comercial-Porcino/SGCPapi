using System.Security.Cryptography;
namespace SGCP.Api.Comun;

/// <summary>Sprint 6 · Código de seguimiento de un pedido: 16 caracteres al azar sin letras que se confundan (O/0, I/1),
/// dentro de lo habitual en los códigos de seguimiento (de 10 a 22). Hay 32^16 (unos 10^24) combinaciones: no se puede adivinar
/// el de otro cliente, a diferencia del correlativo PED-…; además, al crear el pedido se comprueba que no exista y la base
/// lo exige único.</summary>
public static class CodigoSeguimiento
{
    public const int Largo = 16;
    /// <summary>Los primeros pedidos con seguimiento recibieron 10 caracteres: siguen valiendo.</summary>
    public const int LargoMinimo = 10;
    private const string Alfabeto = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
    public static string Nuevo() => RandomNumberGenerator.GetString(Alfabeto, Largo);
    /// <summary>Lo que escribió la persona, en mayúsculas y sin espacios ni guiones.</summary>
    public static string Normalizar(string? codigo) =>
        new((codigo ?? "").ToUpperInvariant().Where(c => Alfabeto.Contains(c)).ToArray());
    public static bool Valido(string normalizado) => normalizado.Length is >= LargoMinimo and <= Largo;
    /// <summary>Enlace público de seguimiento en la web (la misma dirección que usan los enlaces de recuperación de clave).</summary>
    public static string Enlace(IConfiguration config, string codigo) =>
        (config["Recuperacion:UrlWeb"] ?? "http://localhost:5080").TrimEnd('/') + "/Seguimiento/" + codigo;
    /// <summary>El código en grupos de cuatro (7D5M-WX6J-FARW-NRNW), como se imprime y se dicta.</summary>
    /// Los primeros, de 10 caracteres, van en dos grupos de cinco (E8THG-DWZYD), como los muestra la web.
    public static string Mostrar(string codigo) => codigo.Length == LargoMinimo ? codigo[..5] + "-" + codigo[5..]
        : string.Join("-", codigo.Chunk(4).Select(x => new string(x)));
}
