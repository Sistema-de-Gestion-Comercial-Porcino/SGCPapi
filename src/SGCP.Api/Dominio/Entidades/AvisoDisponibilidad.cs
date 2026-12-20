namespace SGCP.Api.Dominio.Entidades;

/// <summary>
/// Sprint 6 · «Avísame cuando vuelva»: un comprador pide que le avisen cuando un producto que no hay vuelva a estar
/// disponible. Ventas ve la lista, le escribe y la marca como avisada.
/// </summary>
public class AvisoDisponibilidad
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ProductoId { get; set; }
    public Guid ClienteId { get; set; }
    public DateTime CreadoEn { get; set; }
    public DateTime? AvisadoEn { get; set; }
    public Guid? AvisadoPorId { get; set; }
    /// <summary>El comprador ya no lo espera.</summary>
    public bool Cancelado { get; set; }

    public Producto Producto { get; set; } = null!;
    public Cliente Cliente { get; set; } = null!;
}
