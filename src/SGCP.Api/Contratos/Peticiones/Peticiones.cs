using System.ComponentModel.DataAnnotations;
using SGCP.Api.Dominio.Enumeraciones;
namespace SGCP.Api.Contratos.Peticiones;

public record AccesoPeticion([Required, MaxLength(80)] string Login, [Required, MaxLength(128)] string Clave);
public record RegistroCompradorPeticion([Required, MaxLength(120)] string Nombre,
        [Required, RegularExpression(@"[a-zA-Z0-9._-]{3,80}")] string Login,
        [Required, EmailAddress, MaxLength(180)] string Correo,
        [Required, MinLength(10), MaxLength(128)] string Clave,
        [MaxLength(30)] string? Telefono);
public record RecuperarPeticion([Required, EmailAddress, MaxLength(180)] string Correo);
public record RestablecerPeticion([Required, MaxLength(200)] string Token, [Required, MinLength(10), MaxLength(128)] string Clave);
public record UsuarioPeticion([Required, MaxLength(120)] string Nombre,
        [Required, RegularExpression(@"[a-zA-Z0-9._-]{3,80}")] string Login,
        [Required, EmailAddress, MaxLength(180)] string Correo,
        [MaxLength(30)] string? Telefono,
        [MaxLength(128)] string? Clave,
        [Required, MinLength(1)] List<Guid> Roles);
public record EstadoUsuarioPeticion(EstadoUsuario Estado);
public record EstadoPeticion(bool Activo);
public record ClientePeticion([Required, MaxLength(120)] string Nombre,
        [Required, MaxLength(60)] string Tipo,
        [Required, MaxLength(30)] string Telefono,
        [MaxLength(250)] string Direccion,
        [MaxLength(40)] string IdentificacionFiscal,
        FormaPago CondicionHabitual,
        [MaxLength(500)] string Observaciones,
        [RegularExpression("CI|NIT|OTRO|SIN_ESPECIFICAR")] string TipoDocumento = "SIN_ESPECIFICAR",
        [EmailAddress, MaxLength(180)] string? Correo = null);
public record TipoClientePeticion([Required, MaxLength(60)] string Nombre, [MaxLength(250)] string? Descripcion);
/// <summary>El cliente activa su cuenta del portal con el teléfono que tiene registrado y el código que le dio la chanchería.</summary>
public record ActivarClientePeticion([Required, MaxLength(30)] string Telefono, [Required, MaxLength(20)] string Codigo,
        [Required, RegularExpression(@"[a-zA-Z0-9._-]{3,80}")] string Login,
        [Required, EmailAddress, MaxLength(180)] string Correo,
        [Required, MinLength(10), MaxLength(128)] string Clave);
public record ClasificacionPeticion([Required, RegularExpression(@"[a-zA-Z0-9_-]{1,20}")] string Codigo,
        [Required, MaxLength(100)] string Nombre,
        TipoProducto Familia,
        [MaxLength(400)] string Descripcion);
public record ProductoPeticion([Required, RegularExpression(@"[a-zA-Z0-9_-]{1,20}")] string Codigo,
        [Required, MaxLength(120)] string Nombre,
        [Required, MaxLength(60)] string Presentacion,
        [Required, RegularExpression(@"kg|g|unidad")] string UnidadVenta,
        [MaxLength(400)] string Descripcion,
        Guid ClasificacionProductoId,
        [Range(typeof(decimal), "0", "9999999", ParseLimitsInInvariantCulture = true, ConvertValueInInvariantCulture = true)] decimal? StockMinimo = null);
/// <summary>Stock mínimo de un producto, en su unidad de venta. Vacío o null quita el aviso.</summary>
public record StockMinimoPeticion([Range(typeof(decimal), "0", "9999999", ParseLimitsInInvariantCulture = true, ConvertValueInInvariantCulture = true)] decimal? StockMinimo);
public record PrecioPeticion([Range(typeof(decimal),
        "0.01",
        "9999999999.99",
        ParseLimitsInInvariantCulture = true,
        ConvertValueInInvariantCulture = true)] decimal CostoReferencia,
        [Range(typeof(decimal),
                "0.01",
                "9999999999.99",
                ParseLimitsInInvariantCulture = true,
                ConvertValueInInvariantCulture = true)] decimal PrecioVenta,
        DateTime VigenteDesde,
        bool ConfirmarMargenNoPositivo = false);
public record FinalizarPrecioPeticion(DateTime VigenteHasta);
public record DetalleCotizacionPeticion(Guid ProductoId,
        [Range(typeof(decimal),
                "0.001",
                "999999.999",
                ParseLimitsInInvariantCulture = true,
                ConvertValueInInvariantCulture = true)] decimal Cantidad,
        [Required, MaxLength(10)] string Unidad,
        [Range(typeof(decimal),
                "0.01",
                "9999999.99",
                ParseLimitsInInvariantCulture = true,
                ConvertValueInInvariantCulture = true)] decimal PrecioUnitario);
public record CotizacionPeticion(Guid ClienteId,
        CanalSolicitud Canal,
        DateTime VigenteHasta,
        [Required, MinLength(1), MaxLength(100)] List<DetalleCotizacionPeticion> Detalles);
public record MotivoPeticion([Required, MaxLength(500)] string Motivo);
/// <summary>Anulación de una nota de venta: el motivo se valida con Validar.Motivo para responder MOTIVO_REQUERIDO.</summary>
public record AnularNotaVentaPeticion([MaxLength(500)] string? Motivo);
public record NuevaVersionPeticion(DateTime VigenteHasta);
public record PedidoPeticion(Guid CotizacionId, DateTime FechaComprometida, FormaPago CondicionPago);
/// <summary>Sprint 6 · Ajuste de un pedido confirmado, acordado con el cliente: cada línea a su nueva cantidad (0 la quita).
/// Solo se reduce; para agregar se cotiza de nuevo.</summary>
public record AjusteLineaPeticion(Guid DetallePedidoId, decimal Cantidad);
public record AjustePedidoPeticion([Required, MinLength(1), MaxLength(100)] List<AjusteLineaPeticion> Lineas, [Required, MaxLength(500)] string Motivo);
/// <summary>Sprint 6 · Regla del descuento por fidelidad.</summary>
public record FidelidadPeticion(bool Activa, int MesesAntiguedad, int PedidosMinimos, decimal Porcentaje);
/// <summary>Sprint 6 · Venta directa: cliente, productos y cómo paga, en un solo paso (precio vigente de cada producto).</summary>
public record LineaVentaRapida(Guid ProductoId, decimal Cantidad);
/// <summary>Pago al momento de la venta. Su número (REC-…) lo pone el sistema; <paramref name="Comprobante"/> es el número de la
/// transferencia, del QR o del cheque, si lo hay.</summary>
/// <summary>Pago de la venta directa. Con <c>Todo</c>, paga el total exacto (con el descuento que corresponda) y se ignora el importe.</summary>
public record PagoVentaRapida(decimal Importe, [Required, StringLength(80)] string Medio, [StringLength(80)] string? Comprobante = null, bool Todo = false);
/// <summary>Venta directa. El cliente es uno registrado (<paramref name="ClienteId"/>) o uno que llega por primera vez
/// (<paramref name="ClienteNuevo"/>), que se registra en la misma operación.</summary>
public record VentaRapidaPeticion(Guid? ClienteId,
    [Required, MinLength(1), MaxLength(100)] List<LineaVentaRapida> Lineas,
    FormaPago Modalidad,
    DateTime? FechaEntrega,
    DateTime? Vencimiento,
    PagoVentaRapida? Pago,
    GarantiaPeticion? Garantia,
    CanalSolicitud Canal = CanalSolicitud.LOCAL,
    bool SeLlevaAhora = false,
    ClientePeticion? ClienteNuevo = null);

/// <summary>Orden de las fotos de un producto; la primera es la portada.</summary>
public record OrdenFotosPeticion([Required, MaxLength(6)] IReadOnlyList<Guid> Ids);
