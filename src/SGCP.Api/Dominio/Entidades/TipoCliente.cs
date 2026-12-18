namespace SGCP.Api.Dominio.Entidades;

/// <summary>Tipo de cliente (Restaurante, Pensión, Consumidor final…). Es un catálogo que administra el negocio: se agregan,
/// renombran y desactivan tipos sin tocar el código. El cliente guarda el nombre del tipo; al renombrarlo se actualizan sus clientes.</summary>
public class TipoCliente
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Nombre { get; set; } = string.Empty;
    /// <summary>Para quién es: ayuda a saber a qué clientes apunta el negocio.</summary>
    public string Descripcion { get; set; } = string.Empty;
    public bool Activo { get; set; } = true;
    public DateTime CreadoEn { get; set; }
}
