using SGCP.Api.Comun;
using SGCP.Api.Dominio.Entidades;
using SGCP.Api.Dominio.Enumeraciones;
namespace SGCP.Api.Patrones.Comercial;

public class PedidoBuilder
{
    private readonly Pedido pedido = new();
    private bool construido;
    public PedidoBuilder ParaCliente(Cliente c) { pedido.ClienteId = c.Id; return this; }
    public PedidoBuilder DesdeCotizacion(Cotizacion c) { pedido.CotizacionId = c.Id; return this; }
    public PedidoBuilder ConCodigo(string codigo) { pedido.Codigo = codigo; return this; }
    public PedidoBuilder ConFechaComprometida(DateTime fecha) { pedido.FechaComprometida = fecha; return this; }
    public PedidoBuilder ConCondicionPago(FormaPago pago) { pedido.CondicionPago = pago; return this; }
    public PedidoBuilder AgregarDetalle(Guid productoId,
            decimal cantidad,
            string unidad,
            decimal precioAcordado,
            decimal costoReferenciaAcordado)
    {
        if (construido)
            throw ReglaException.EnCampo("DETALLE_INVALIDO", "El pedido ya fue construido. Inicia otra confirmación para agregar productos.", "CotizacionId");
        if (cantidad <= 0)
            throw ReglaException.EnCampo("DETALLE_INVALIDO", $"Pedido {pedido.Codigo}: la cantidad del producto debe ser positiva. Corrige la cotización antes de confirmar.", "Cantidad", cantidad);
        if (precioAcordado <= 0)
            throw ReglaException.EnCampo("DETALLE_INVALIDO", $"Pedido {pedido.Codigo}: el precio acordado debe ser positivo. Revisa la cotización.", "PrecioUnitario", precioAcordado);
        if (costoReferenciaAcordado <= 0)
            throw ReglaException.EnCampo("DETALLE_INVALIDO", $"Pedido {pedido.Codigo}: el producto no tiene un costo de referencia positivo. Revisa su vigencia antes de confirmar.", "CostoReferencia", costoReferenciaAcordado);
        if (string.IsNullOrWhiteSpace(unidad))
            throw ReglaException.EnCampo("DETALLE_INVALIDO", $"Pedido {pedido.Codigo}: el producto necesita una unidad de venta. Revisa su ficha y la cotización.", "Unidad");
        pedido.Detalles.Add(new DetallePedido
        {
            ProductoId = productoId,
            CantidadSolicitada = cantidad,
            CantidadConfirmada = cantidad,
            CantidadAcordada = cantidad,
            Unidad = unidad,
            PrecioAcordado = precioAcordado,
            CostoReferenciaAcordado = costoReferenciaAcordado
        });
        return this;
    }
    public Pedido Construir()
    {
        if (construido
            || pedido.Detalles.Count == 0
            || pedido.ClienteId == Guid.Empty
            || pedido.CotizacionId == Guid.Empty
            || string.IsNullOrWhiteSpace(pedido.Codigo)
            || pedido.FechaComprometida <= DateTime.UtcNow)
            throw new ReglaException("PEDIDO_INCOMPLETO", "Revisa el cliente, cotización, fecha y detalles.", 400).ConDetalle("FechaComprometida", null, "Pedido " + pedido.Codigo);
        construido = true;
        pedido.Fecha = DateTime.UtcNow;
        pedido.CodigoSeguimiento ??= CodigoSeguimiento.Nuevo();
        pedido.EstadoComercial = EstadoComercial.CONFIRMADO;
        pedido.EstadoPreparacion = EstadoPreparacion.PENDIENTE;
        pedido.CostoEstimadoConfirmado = Consultas.Dinero(pedido.Detalles.Sum(d => d.CantidadConfirmada * d.CostoReferenciaAcordado));
        pedido.MargenEstimadoConfirmado = Consultas.Dinero(pedido.Detalles.Sum(d => d.CantidadConfirmada * (d.PrecioAcordado - d.CostoReferenciaAcordado)));
        return pedido;
    }
}
