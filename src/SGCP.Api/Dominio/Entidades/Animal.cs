using SGCP.Api.Dominio;
using SGCP.Api.Dominio.Enumeraciones;

namespace SGCP.Api.Dominio.Entidades;

public class Animal : IEliminable
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Identificacion { get; set; } = string.Empty;
    public string Procedencia { get; set; } = string.Empty;
    public string Proveedor { get; set; } = string.Empty;
    public decimal PesoIngreso
    {
        get; set;
    }
    public EstadoAnimal Estado
    {
        get; set;
    }
    public DateTime FechaIngreso
    {
        get; set;
    }
    public bool Activo
    {
        get; set;
    }

    public DateTime? EliminadoEn { get; set; }
    public Guid? EliminadoPorId { get; set; }
    public string MotivoEliminacion { get; set; } = string.Empty;
}
