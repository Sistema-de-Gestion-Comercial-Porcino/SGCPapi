using SGCP.Api.Dominio;
using SGCP.Api.Dominio.Enumeraciones;

namespace SGCP.Api.Dominio.Entidades;

public class Ruta : IEliminable
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Codigo { get; set; } = string.Empty;
    public Guid TransporteId
    {
        get; set;
    }
    public Guid ResponsableId
    {
        get; set;
    }
    public DateTime Fecha
    {
        get; set;
    }
    public string Zona { get; set; } = string.Empty;
    public EstadoRuta Estado
    {
        get; set;
    }
    public DateTime? SalidaReal
    {
        get; set;
    }
    public DateTime? RetornoReal
    {
        get; set;
    }

    public DateTime? EliminadoEn { get; set; }
    public Guid? EliminadoPorId { get; set; }
    public string MotivoEliminacion { get; set; } = string.Empty;
}
