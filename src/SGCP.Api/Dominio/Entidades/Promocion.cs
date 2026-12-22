using SGCP.Api.Dominio.Enumeraciones;
namespace SGCP.Api.Dominio.Entidades;

/// <summary>
/// Sprint 6 · Promoción comercial. Una <b>oferta</b> baja el precio de un producto entre dos fechas y se ve en la tienda;
/// un <b>cupón</b> es un código que el cliente escribe al pedir y descuenta todo el pedido, con un tope de usos si se quiere.
/// Un pedido lleva un solo descuento: al confirmarlo se aplica el mayor entre fidelización, ofertas y cupón.
/// </summary>
public class Promocion
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public TipoPromocion Tipo { get; set; }
    public string Nombre { get; set; } = string.Empty;
    /// <summary>Código del cupón en mayúsculas; null en las ofertas.</summary>
    public string? Codigo { get; set; }
    /// <summary>Producto de la oferta; null en los cupones (valen para todo el pedido).</summary>
    public Guid? ProductoId { get; set; }
    public decimal Porcentaje { get; set; }
    public DateTime Desde { get; set; }
    public DateTime Hasta { get; set; }
    /// <summary>Cuántos pedidos pueden usar el cupón; null = sin tope.</summary>
    public int? UsosMaximos { get; set; }
    public int Usos { get; set; }
    public bool Activa { get; set; } = true;
    public DateTime CreadaEn { get; set; }
    public Guid CreadaPorId { get; set; }

    public Producto? Producto { get; set; }

    public bool VigenteEn(DateTime momento) => Activa && Desde <= momento && momento <= Hasta && (UsosMaximos is null || Usos < UsosMaximos);
}
