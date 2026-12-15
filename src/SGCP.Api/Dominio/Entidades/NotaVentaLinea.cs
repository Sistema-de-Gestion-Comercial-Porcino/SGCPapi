namespace SGCP.Api.Dominio.Entidades;

public class NotaVentaLinea
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid NotaVentaId { get; set; }
    public int Orden { get; set; }
    public decimal Cantidad { get; set; }
    public string Unidad { get; set; } = string.Empty;
    public string Concepto { get; set; } = string.Empty;
    public decimal PrecioUnitario { get; set; }
    public decimal Subtotal { get; set; }
}
