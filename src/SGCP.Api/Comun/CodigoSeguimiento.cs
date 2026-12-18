using System.Security.Cryptography;
namespace SGCP.Api.Comun;

/// <summary>Sprint 6 · Código de seguimiento de un pedido: 10 caracteres al azar sin letras que se confundan (O/0, I/1).
/// Con 32^10 combinaciones no se puede adivinar el de otro cliente, a diferencia del correlativo PED-….</summary>
public static class CodigoSeguimiento
{
    private const string Alfabeto = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
    public static string Nuevo() => RandomNumberGenerator.GetString(Alfabeto, 10);
    /// <summary>Lo que escribió la persona, en mayúsculas y sin espacios ni guiones.</summary>
    public static string Normalizar(string? codigo) =>
        new((codigo ?? "").ToUpperInvariant().Where(c => Alfabeto.Contains(c)).ToArray());
}
