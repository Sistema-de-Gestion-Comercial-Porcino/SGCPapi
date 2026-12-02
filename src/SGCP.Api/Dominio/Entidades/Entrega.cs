using SGCP.Api.Dominio.Enumeraciones;

namespace SGCP.Api.Dominio.Entidades;

public class Entrega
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
}
