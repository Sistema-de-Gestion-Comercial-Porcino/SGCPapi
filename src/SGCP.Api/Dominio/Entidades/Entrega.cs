using SGCP.Api.Dominio;
using SGCP.Api.Dominio.Enumeraciones;

namespace SGCP.Api.Dominio.Entidades;

public class Entrega : IEliminable
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid PedidoId
    {
        get; set;
    }
    public Guid? RutaId
    {
        get; set;
    }
    public Guid ResponsableId
    {
        get; set;
    }
    public ModalidadEntrega Modalidad
    {
        get; set;
    }
    public EstadoEntrega Estado
    {
        get; set;
    }
    public int Version
    {
        get; set;
    }
    public DateTime FechaPrevista
    {
        get; set;
    }
    /// <summary>Sprint 6 · Cuándo quedó preparada (lista para salir o para recoger), para el seguimiento del cliente.</summary>
    public DateTime? PreparadaEn { get; set; }
    /// <summary>Sprint 6 · Cuándo salió a reparto.</summary>
    public DateTime? DespachadaEn { get; set; }
    public DateTime? FechaReal
    {
        get; set;
    }
    public DateTime? FechaConfirmacion
    {
        get; set;
    }
    public string Receptor { get; set; } = string.Empty;
    public string ObservacionRecepcion { get; set; } = string.Empty;
    /// <summary>H-04 · Resolución comercial acordada con el cliente («TIPO: motivo»); vacía si no se resolvió.</summary>
    public string ResolucionComercial { get; set; } = string.Empty;
    public DateTime? ResueltaEn { get; set; }
    public Guid? ResueltaPorId { get; set; }
    public int OrdenEnRuta
    {
        get; set;
    }

    public DateTime? EliminadoEn { get; set; }
    public Guid? EliminadoPorId { get; set; }
    public string MotivoEliminacion { get; set; } = string.Empty;
}
