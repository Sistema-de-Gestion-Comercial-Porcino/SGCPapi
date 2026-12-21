using SGCP.Api.Dominio;
using SGCP.Api.Dominio.Enumeraciones;
namespace SGCP.Api.Dominio.Entidades;

public class Cliente : IEliminable
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Nombre { get; set; } = string.Empty;
    public string Tipo { get; set; } = string.Empty;
    public string Telefono { get; set; } = string.Empty;
    /// <summary>Correo del cliente (opcional): para avisos y para su cuenta del portal.</summary>
    public string Correo { get; set; } = string.Empty;
    public string Direccion { get; set; } = string.Empty;
    public string IdentificacionFiscal { get; set; } = string.Empty;
    public string TipoDocumento { get; set; } = "SIN_ESPECIFICAR";
    public FormaPago CondicionHabitual { get; set; } = FormaPago.CONTADO;
    public bool Activo { get; set; } = true;
    public DateTime FechaAlta { get; set; }
    public string Observaciones { get; set; } = string.Empty;
    /// <summary>Sprint 6 · El cliente aceptó que le escriban por WhatsApp cuando hay ofertas o cupones.</summary>
    public bool RecibeOfertas { get; set; }
    /// <summary>Desde cuándo aceptó (o null si no aceptó); sirve de constancia del consentimiento.</summary>
    public DateTime? RecibeOfertasDesde { get; set; }

    public ICollection<Pedido> Pedidos { get; set; } = new List<Pedido>();
    public ICollection<Usuario> CuentasPortal { get; set; } = new List<Usuario>();

    public DateTime? EliminadoEn { get; set; }
    public Guid? EliminadoPorId { get; set; }
    public string MotivoEliminacion { get; set; } = string.Empty;
}
