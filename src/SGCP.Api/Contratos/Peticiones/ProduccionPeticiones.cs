using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using SGCP.Api.Dominio.Enumeraciones;

namespace SGCP.Api.Contratos.Peticiones;

public record AnimalPeticion(
    [Required, StringLength(80)] string Identificacion,
    [Required, StringLength(300)] string Procedencia,
    [Required, StringLength(180)] string Proveedor,
    decimal PesoIngreso);
public record SanidadPeticion([property: JsonRequired] ResultadoSanitario Resultado,
    [Required, StringLength(1000)] string Observacion, DateTime Fecha);
public record OrdenPeticion(TipoOrdenProduccion Tipo, Guid? AnimalId,
    DateTime InicioPrevisto, DateTime FinPrevisto, [StringLength(1000)] string Observacion = "",
    [MaxLength(100)] List<PrevisionPeticion>? Previsiones = null);
public record PrevisionPeticion(Guid ProductoId, decimal CantidadEstimada, [Required, StringLength(20)] string Unidad);
/// <summary>Un producto obtenido. Sin <paramref name="CodigoLote"/>, el sistema numera el lote (LOT-001, LOT-002…).</summary>
public record ResultadoPeticion(Guid ProductoId, [StringLength(80)] string? CodigoLote, DateTime Vencimiento);
public record ConfirmarProduccionPeticion([Required, MinLength(1), MaxLength(100)] List<ResultadoPeticion> Resultados);
public record InsumoPeticion(Guid ExistenciaId, decimal Cantidad, Guid ReferenciaUnica);
/// <summary>Lote comprado a otro proveedor. Sin <paramref name="Codigo"/>, el sistema lo numera (LOT-…); la guía o factura del
/// proveedor va en <paramref name="Referencia"/>.</summary>
public record LoteExternoPeticion(Guid ProductoId, [StringLength(80)] string? Codigo,
    [Required, StringLength(180)] string Referencia, [Required, StringLength(500)] string Procedencia,
    DateTime FechaProduccion, DateTime Vencimiento);
/// <summary>Pesaje de un lote. En kg o g se envían <paramref name="PesoBruto"/> y <paramref name="Tara"/>; en un lote por
/// unidad se envía solo <paramref name="Cantidad"/> (entera).</summary>
public record PesajePeticion(Guid LoteId, decimal? PesoBruto, decimal? Tara,
    [Required, StringLength(20)] string Unidad, [StringLength(1000)] string Observacion = "", decimal? Cantidad = null);
/// <summary>Entrada física: se elige la cámara de la lista; <paramref name="Ubicacion"/> es un detalle opcional (estante o nivel).</summary>
public record EntradaPeticion(Guid PesajeId, Guid CamaraId, [StringLength(90)] string? Ubicacion = null);
public record ReservaPeticion(Guid DetallePedidoId, Guid ExistenciaId, decimal Cantidad);
/// <summary>Lectura de frío. Desde S-E la cámara se elige de la lista (<paramref name="CamaraId"/>); <paramref name="Ubicacion"/>
/// queda como texto (se completa con el nombre de la cámara si llega vacío) y es obligatoria solo sin cámara.</summary>
public record FrioPeticion(Guid? LoteId, decimal Temperatura, [property: JsonRequired] EvaluacionFrio Evaluacion,
    [StringLength(180)] string? Ubicacion, DateTime Fecha,
    [Required, StringLength(1000)] string Observacion, Guid? EntregaId = null, DateTime? InicioFalla = null, Guid? CamaraId = null);
public record CargoPeticion(Guid PedidoId, [Required, StringLength(300)] string Concepto, decimal Importe,
    [Required, StringLength(300)] string AcuerdoServicio, DateTime PrestadoEn);
