namespace SGCP.Api.Contratos.Respuestas;

public record AplicacionReciboRespuesta(Guid PedidoId, string Pedido, string Concepto, decimal Importe);

public record ReciboRespuesta(
    Guid Id,
    string Referencia,
    DateTime Fecha,
    string Medio,
    decimal Importe,
    string ImporteEnLetras,
    string Tipo,
    string NombreCliente,
    string? DocumentoCliente,
    Guid RegistradoPorId,
    bool Anulado,
    string? MotivoAnulacion,
    IReadOnlyList<AplicacionReciboRespuesta> Aplicaciones,
    decimal SaldoActualCliente,
    Guid? PedidoId = null,
    decimal? ImporteDevuelto = null,
    DateTime? FechaDevolucion = null,
    string? MedioDevolucion = null,
    string? ReferenciaDevolucion = null,
    string? PedidoCodigo = null,
    string? Comprobante = null);
