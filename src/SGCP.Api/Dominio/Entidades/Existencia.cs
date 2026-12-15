using SGCP.Api.Dominio.Enumeraciones;

namespace SGCP.Api.Dominio.Entidades;

public class Existencia
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid LoteId
    {
        get; set;
    }
    public Guid ProductoId
    {
        get; set;
    }
    /// <summary>Texto escrito a mano antes de las cámaras, o detalle opcional (estante o nivel). Se conserva para el historial.</summary>
    public string Ubicacion { get; set; } = string.Empty;
    /// <summary>Cámara donde está guardada; nula en existencias anteriores a la gestión de cámaras.</summary>
    public Guid? CamaraId
    {
        get; set;
    }
    public decimal CantidadFisica
    {
        get; set;
    }
}
