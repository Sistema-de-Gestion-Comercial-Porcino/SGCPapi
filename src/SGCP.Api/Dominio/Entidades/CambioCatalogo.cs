namespace SGCP.Api.Dominio.Entidades;

/// <summary>
/// Sprint 6 · Un cambio del catálogo hecho en la app sin señal (crear un producto, editar sus datos o cambiar su precio)
/// que ya se aplicó. Su Id es la clave única que puso la app: si el envío se repite porque la señal se cortó a mitad de camino,
/// se responde lo mismo sin volver a aplicarlo. Guarda cuándo se escribió y cuándo llegó para el historial.
/// </summary>
public class CambioCatalogo
{
    public Guid Id { get; set; }
    public Guid ProductoId { get; set; }
    /// <summary>CREAR, EDITAR o PRECIO.</summary>
    public string Tipo { get; set; } = string.Empty;
    public Guid AutorId { get; set; }
    public DateTime EscritoEn { get; set; }
    public DateTime RecibidoEn { get; set; }
    /// <summary>Resumen legible de lo que se aplicó, por ejemplo «Precio Bs 45,00 → Bs 48,00».</summary>
    public string Resumen { get; set; } = string.Empty;
}
