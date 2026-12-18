using System.ComponentModel.DataAnnotations;
using SGCP.Api.Dominio.Enumeraciones;

namespace SGCP.Api.Contratos.Peticiones;

public record CondicionPeticion(FormaPago Modalidad, decimal ImporteAutorizado, DateTime? Vencimiento);
public record AplicacionPeticion(Guid CargoId, decimal Importe);
/// <summary>Pago de un cliente. El número del pago (REC-…) lo pone el sistema. <paramref name="Comprobante"/> es el número de la
/// transferencia, del QR o del cheque, si lo hay. Sin <paramref name="Aplicaciones"/>, el importe se reparte solo entre los cargos
/// con saldo, del más antiguo al más nuevo (solo los de <paramref name="PedidoId"/> si se indica).
/// <paramref name="ClaveOperacion"/> evita cobrar dos veces el mismo envío.</summary>
public record PagoPeticion(Guid ClienteId, decimal Importe, DateTime Fecha, [Required, StringLength(80)] string Medio,
    [MaxLength(100)] List<AplicacionPeticion>? Aplicaciones = null, [StringLength(80)] string? Comprobante = null,
    Guid? PedidoId = null, Guid? ClaveOperacion = null);
/// <summary>Seña de un pedido. Su número (REC-…) lo pone el sistema; <paramref name="Comprobante"/> es opcional.</summary>
public record SenaPeticion(Guid PedidoId, decimal Importe, DateTime Fecha, [Required, StringLength(80)] string Medio,
    [StringLength(80)] string? Comprobante = null, Guid? ClaveOperacion = null);
public record AplicarSenaPeticion(Guid CargoId);
public record ResolucionSenaPeticion([Required, StringLength(1000)] string Motivo,
    decimal? ImporteDevuelto = null, DateTime? FechaDevolucion = null,
    [StringLength(80)] string? MedioDevolucion = null, [StringLength(80)] string? ReferenciaDevolucion = null);
/// <summary>H-04 · Resolución comercial de una entrega OBSERVADA o DESPACHADA. Importe solo para DESCONTAR; CargoId solo para ANULAR_CARGO.</summary>
public record ResolucionPeticion(TipoResolucion Tipo, decimal? Importe, Guid? CargoId, [Required, StringLength(1000)] string Motivo, int VersionActual);
public record TransportePeticion([Required, StringLength(80)] string Codigo, TipoTransporte Modalidad,
    [Required, StringLength(180)] string Transportista, [Required, StringLength(100)] string Contacto,
    [Required, StringLength(40)] string Placa, [Required, StringLength(300)] string DescripcionVehiculo,
    [Required, StringLength(300)] string Conservacion);
public record RutaPeticion(Guid TransporteId, Guid ResponsableId, DateTime Fecha,
    [Required, StringLength(180)] string Zona);
public record EntregaPeticion(Guid PedidoId, Guid? RutaId, Guid ResponsableId, ModalidadEntrega Modalidad,
    DateTime FechaPrevista, int OrdenEnRuta = 1);
public record ReasignarPeticion(Guid ResponsableId, Guid? RutaId, int VersionActual,
    [Required, StringLength(1000)] string Motivo);
public record EvidenciaPeticion([Required, StringLength(40)] string Tipo,
    [Required, MaxLength(700000)] string ContenidoBase64);
public record RecepcionPeticion(Guid ClaveUnica, Guid EntregaId, int VersionBase, Guid AutorId, DateTime FechaReal, decimal PesoRecibido, [Required, StringLength(20)] string Unidad,
    bool Conforme, [Required, StringLength(180)] string Receptor, [StringLength(1000)] string Observacion,
    [Required, MinLength(1), MaxLength(3)] List<EvidenciaPeticion> Evidencias);
public record SincronizarPeticion([Required, MinLength(1), MaxLength(20)] List<RecepcionPeticion> Recepciones);
public record RevisarRecepcionPeticion(bool Aplicar, int VersionActual, [Required, StringLength(1000)] string Motivo);
/// <summary>Sprint 6 · Garantía del crédito.</summary>
public record GarantiaPeticion(TipoGarantia Tipo, decimal Importe, [Required, StringLength(300)] string Descripcion, [StringLength(80)] string? Referencia);
