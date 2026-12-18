using SGCP.Api.Dominio.Enumeraciones;

namespace SGCP.Api.Dominio.Entidades;

/// <summary>Sprint 6 · Garantía del crédito: para vender a crédito el cliente deja un respaldo de al menos el 30 % del crédito
/// (depósito, cheque, pagaré o prenda). Se devuelve al pagar todo, o se ejecuta si el crédito vence con saldo.</summary>
public class Garantia
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid PedidoId { get; set; }
    public Guid ClienteId { get; set; }
    public TipoGarantia Tipo { get; set; }
    public decimal Importe { get; set; }
    /// <summary>Qué es: banco y número del cheque, bien prendado, etc.</summary>
    public string Descripcion { get; set; } = string.Empty;
    public string Referencia { get; set; } = string.Empty;
    public DateTime Fecha { get; set; }
    public Guid ResponsableId { get; set; }
    public EstadoGarantia Estado { get; set; } = EstadoGarantia.VIGENTE;
    public DateTime? CerradaEn { get; set; }
    public Guid? CerradaPorId { get; set; }
    public string MotivoCierre { get; set; } = string.Empty;
    /// <summary>Pago con el que se cobró la deuda al ejecutar la garantía.</summary>
    public Guid? PagoId { get; set; }
}
