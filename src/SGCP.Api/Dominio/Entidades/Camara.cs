using SGCP.Api.Dominio;
using SGCP.Api.Dominio.Enumeraciones;

namespace SGCP.Api.Dominio.Entidades;

/// <summary>
/// Cámara o lugar de almacén. La entrada física y el control de frío eligen una cámara de esta lista en lugar de
/// escribir la ubicación a mano. La capacidad se mide en kg; los lotes por unidad no ocupan kg y se cuentan aparte.
/// </summary>
public class Camara : IEliminable
{
    public Guid Id { get; set; } = Guid.NewGuid();
    /// <summary>Código único, por ejemplo CAM-001 (hasta 20 caracteres).</summary>
    public string Codigo { get; set; } = string.Empty;
    /// <summary>Nombre visible, por ejemplo «Cámara 1» (hasta 80 caracteres).</summary>
    public string Nombre { get; set; } = string.Empty;
    public TipoCamara Tipo { get; set; }
    /// <summary>Capacidad en kg; siempre mayor que cero.</summary>
    public decimal CapacidadKg { get; set; }
    /// <summary>Temperatura mínima en °C; nula en AMBIENTE.</summary>
    public decimal? TemperaturaMinima { get; set; }
    /// <summary>Temperatura máxima en °C; nula en AMBIENTE.</summary>
    public decimal? TemperaturaMaxima { get; set; }
    public bool Activa { get; set; } = true;

    public DateTime? EliminadoEn { get; set; }
    public Guid? EliminadoPorId { get; set; }
    public string MotivoEliminacion { get; set; } = string.Empty;
}
