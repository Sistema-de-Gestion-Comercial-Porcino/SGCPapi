using Microsoft.EntityFrameworkCore;
using SGCP.Api.Comun;
using SGCP.Api.Contratos.Peticiones;
using SGCP.Api.Contratos.Respuestas;
using SGCP.Api.Datos;
using SGCP.Api.Dominio.Entidades;
using SGCP.Api.Dominio.Enumeraciones;
using SGCP.Api.Seguridad;
namespace SGCP.Api.Servicios;

public class ServicioCotizaciones(SgcpContext db,
        UnidadTrabajo unidad,
        ServicioAuditoria auditoria,
        ServicioPrecios precios,
        GeneradorCodigo codigos,
        ActorActual actor,
        ServicioEliminacion eliminacion,
        ServicioPromociones promociones)
{
    public IQueryable<Cotizacion> Consulta() => db.Cotizaciones.Include(x => x.Cliente)
        .Include(x => x.Detalles)
        .ThenInclude(x => x.Producto)
        .Include(x => x.Pedido);
    public async Task Vencer()
    {
        var vencidas = await db.Cotizaciones.Where(x => x.Estado == EstadoCotizacion.PRESENTADA
            && x.VigenteHasta <= DateTime.UtcNow
            && (!actor.Comprador || x.ClienteId == actor.ClienteId))
            .ToListAsync();
        foreach (var c in vencidas)
        { c.Estado = EstadoCotizacion.VENCIDA; auditoria.Registrar("VENCER", "Cotizacion", c.Id); }
        if (vencidas.Count > 0)
            await db.SaveChangesAsync();
    }
    public async Task<Cotizacion> Obtener(Guid id)
    {
        var c = await Consulta()
            .SingleOrDefaultAsync(x => x.Id == id) ?? throw new ReglaException("NO_ENCONTRADO", "Cotización no encontrada.", 404).ConDetalle("Id", null, "Cotización seleccionada");
        actor.VerCliente(c.ClienteId);
        return c;
    }
    public Task<Guid> Solicitar(Guid? id, SolicitudCotizacionPeticion p) => unidad.Ejecutar(async () =>
    {
        if (!actor.Comprador || actor.ClienteId is not Guid clienteId)
            throw new ReglaException("COMPRADOR_REQUERIDO", "Inicia sesión con una cuenta de comprador vinculada a un cliente.", 403).ConDetalle("ClienteId", null, "Cotización seleccionada");
        if (!await db.Clientes.AnyAsync(x => x.Id == clienteId && x.Activo))
            throw new ReglaException("CLIENTE_NO_ACTIVO", "Tu ficha de cliente está inactiva; contacta a Ventas.", 400).ConDetalle("ClienteId", null, "Cotización seleccionada");
        if (p.Detalles is null || p.Detalles.Count is < 1 or > 100 || p.Detalles.Any(x => x is null))
            throw new ReglaException("DATOS_INVALIDOS", "Selecciona entre 1 y 100 productos.", 400).ConDetalle("Detalles", null, "Cotización seleccionada");

        var c = id is null
            ? new Cotizacion { Codigo = await codigos.SiguienteAsync("COT"), Fecha = DateTime.UtcNow,
                ClienteId = clienteId, Canal = CanalSolicitud.PORTAL }
            : await Obtener(id.Value);
        if (c.Estado != EstadoCotizacion.BORRADOR || c.VigenteHasta is not null || c.Canal != CanalSolicitud.PORTAL)
            throw new ReglaException("SOLICITUD_YA_REVISADA", "Ventas ya preparó esta cotización; solicita los cambios mediante su respuesta.").ConDetalle("Detalles", null, "Cotización " + c.Codigo);
        await VerificarVersion(c.Id);
        if (id is not null) db.DetallesCotizacion.RemoveRange(c.Detalles);
        c.Detalles = new List<DetalleCotizacion>();
        foreach (var d in p.Detalles)
        {
            if (d.Cantidad <= 0 || d.Cantidad > 999999.999m || d.Cantidad != decimal.Round(d.Cantidad, 3))
                throw new ReglaException("CANTIDAD_INVALIDA", "Indica una cantidad positiva con hasta tres decimales.", 400).ConDetalle($"Detalles[{p.Detalles.IndexOf(d)}].Cantidad", d.Cantidad, "Cotización " + c.Codigo + " · fila " + (p.Detalles.IndexOf(d) + 1));
            var producto = await db.Productos.SingleOrDefaultAsync(x => x.Id == d.ProductoId && x.Activo)
                ?? throw new ReglaException("PRODUCTO_NO_ACTIVO", "Uno de los productos ya no está disponible; revisa tu solicitud.", 400).ConDetalle($"Detalles[{p.Detalles.IndexOf(d)}].ProductoId", d.ProductoId, "Cotización " + c.Codigo + " · fila " + (p.Detalles.IndexOf(d) + 1));
            c.Detalles.Add(new DetalleCotizacion { ProductoId = producto.Id, Cantidad = d.Cantidad, Unidad = producto.UnidadVenta });
        }
        // Sprint 6: el cupón se revisa al pedir; al confirmar se aplica si es el mayor descuento.
        c.Cupon = await promociones.ValidarCupon(p.Cupon);
        if (id is null) db.Cotizaciones.Add(c);
        else db.DetallesCotizacion.AddRange(c.Detalles);
        auditoria.Registrar(id is null ? "SOLICITAR" : "EDITAR_SOLICITUD", "Cotizacion", c.Id);
        return c.Id;
    });
    public Task<Guid> Guardar(Guid? id, CotizacionPeticion p) => unidad.Ejecutar(async () =>
    {
        if (!await db.Clientes.AnyAsync(x => x.Id == p.ClienteId && x.Activo))
            throw new ReglaException("CLIENTE_NO_ACTIVO", "Selecciona un cliente activo.", 400).ConDetalle("ClienteId", p.ClienteId, "Cotización seleccionada");
        if (Consultas.Utc(p.VigenteHasta) <= DateTime.UtcNow)
            throw new ReglaException("VIGENCIA_INVALIDA", "La cotización debe vencer en el futuro.", 400).ConDetalle("VigenteHasta", p.VigenteHasta, "Cotización seleccionada");
        var c = id is null ? new Cotizacion { Codigo = await codigos.SiguienteAsync("COT"), Fecha = DateTime.UtcNow } : await Obtener(id.Value);
        if (c.Estado != EstadoCotizacion.BORRADOR)
            throw new ReglaException("TRANSICION_INVALIDA", "Crea una versión nueva para modificar una cotización presentada.").ConDetalle("Id", null, "Cotización " + c.Codigo);
        await VerificarVersion(c.Id);
        c.ClienteId = p.ClienteId;
        c.Canal = p.Canal;
        c.VigenteHasta = Consultas.Utc(p.VigenteHasta);
        // Sprint 6: sin cupón en la petición se conserva el que pidió el cliente; "" lo quita.
        if (p.Cupon is not null)
            c.Cupon = await promociones.ValidarCupon(p.Cupon);
        if (id is not null)
            db.DetallesCotizacion.RemoveRange(c.Detalles);
        c.Detalles = new List<DetalleCotizacion>();
        foreach (var d in p.Detalles)
        {
            var producto = await db.Productos.SingleOrDefaultAsync(x => x.Id == d.ProductoId
                && x.Activo) ?? throw new ReglaException("PRODUCTO_NO_ACTIVO", "Uno de los productos no está habilitado.").ConDetalle($"Detalles[{p.Detalles.IndexOf(d)}].ProductoId", d.ProductoId, "Cotización " + c.Codigo + " · fila " + (p.Detalles.IndexOf(d) + 1));
            if (producto.UnidadVenta != d.Unidad)
                throw new ReglaException("UNIDAD_INCOMPATIBLE", "Usa la unidad de venta del producto.", 400).ConDetalle($"Detalles[{p.Detalles.IndexOf(d)}].Unidad", d.Unidad, "Producto " + producto.Codigo + " · " + producto.Nombre);
            if (d.Cantidad != decimal.Round(d.Cantidad, 3) || d.PrecioUnitario != Consultas.Dinero(d.PrecioUnitario))
                throw new ReglaException("DECIMALES_INVALIDOS", "Cantidad: tres decimales. Precio: dos.", 400).ConDetalle($"Detalles[{p.Detalles.IndexOf(d)}].Cantidad", d.Cantidad, "Producto " + producto.Codigo + " · " + producto.Nombre);
            if (await precios.Vigente(d.ProductoId) is null)
                throw new ReglaException("SIN_PRECIO_VIGENTE", "El producto requiere costo y precio vigentes.").ConDetalle($"Detalles[{p.Detalles.IndexOf(d)}].ProductoId", d.ProductoId, "Producto " + producto.Codigo + " · " + producto.Nombre);
            c.Detalles.Add(new DetalleCotizacion
            {
                ProductoId = d.ProductoId,
                Cantidad = d.Cantidad,
                Unidad = d.Unidad,
                PrecioUnitario = d.PrecioUnitario,
                Subtotal = Consultas.Dinero(d.Cantidad * d.PrecioUnitario)
            });
        }
        if (id is null)
            db.Cotizaciones.Add(c);
        else
            db.DetallesCotizacion.AddRange(c.Detalles);
        auditoria.Registrar(id is null ? "CREAR" : "EDITAR", "Cotizacion", c.Id);
        return c.Id;
    });
    public Task<bool> Cambiar(Guid id, EstadoCotizacion estado, string motivo = "") => unidad.Ejecutar(async () =>
    {
        var c = await Obtener(id);
        Validar.NoEliminado(c, $"La cotización {c.Codigo}", "id");
        await VerificarVersion(id);
        if (c.VigenteHasta is null)
            throw new ReglaException("SOLICITUD_PENDIENTE", "Ventas debe revisar los productos, precios y vigencia antes de presentar la cotización.").ConDetalle("VigenteHasta", null, "Cotización " + c.Codigo);
        var esperado = estado == EstadoCotizacion.PRESENTADA ? EstadoCotizacion.BORRADOR : EstadoCotizacion.PRESENTADA;
        if (c.VigenteHasta <= DateTime.UtcNow)
            throw new ReglaException("COTIZACION_NO_VIGENTE", "La cotización venció; prepara otra versión.").ConDetalle("VigenteHasta", null, "Cotización " + c.Codigo);
        if (c.Estado != esperado)
            throw new ReglaException("TRANSICION_INVALIDA", "Esta acción no corresponde al estado actual.").ConDetalle("Id", null, "Cotización " + c.Codigo);
        if (c.Detalles.Any(x => !x.Producto.Activo))
            throw new ReglaException("PRODUCTO_NO_ACTIVO", "Revisa los productos de esta versión antes de continuar.").ConDetalle("ProductoId", null, "Cotización " + c.Codigo);
        if (c.Detalles.Count == 0)
            throw new ReglaException("COTIZACION_SIN_DETALLE", "Agrega al menos un producto.").ConDetalle("Detalles", null, "Cotización " + c.Codigo);
        if (estado == EstadoCotizacion.RECHAZADA && string.IsNullOrWhiteSpace(motivo))
            throw new ReglaException("MOTIVO_REQUERIDO", "Registra el motivo de la respuesta.", 400).ConDetalle("Motivo", null, "Cotización " + c.Codigo);
        if (!c.Cliente.Activo)
            throw new ReglaException("CLIENTE_NO_ACTIVO", "El cliente fue desactivado.").ConDetalle("ClienteId", null, "Cotización " + c.Codigo);
        c.Estado = estado;
        c.MotivoRespuesta = motivo.Trim();
        auditoria.Registrar(estado.ToString(), "Cotizacion", id);
        return true;
    });
    /// <summary>
    /// Sprint 6 · El comprador cancela su solicitud o cotización mientras no sea pedido (pendiente de revisión, con la
    /// oferta presentada o aceptada sin confirmar). Un pedido ya confirmado se cancela hablando con la chanchería.
    /// </summary>
    public Task<bool> CancelarPorCliente(Guid id, string? motivo) => unidad.Ejecutar(async () =>
    {
        if (!actor.Comprador)
            throw new ReglaException("COMPRADOR_REQUERIDO", "Solo el comprador cancela su propia solicitud; el personal la rechaza.", 403);
        var c = await Obtener(id);
        Validar.NoEliminado(c, $"La cotización {c.Codigo}", "id");
        if (c.Pedido is not null)
            throw new ReglaException("COTIZACION_YA_TIENE_PEDIDO", "Esta cotización ya es un pedido confirmado; para cancelarlo comunícate con la chanchería.").ConDetalle("Id", null, "Cotización " + c.Codigo);
        if (c.Estado is not (EstadoCotizacion.BORRADOR or EstadoCotizacion.PRESENTADA or EstadoCotizacion.ACEPTADA))
            throw new ReglaException("TRANSICION_INVALIDA", "Esta cotización ya está cerrada.").ConDetalle("Id", null, "Cotización " + c.Codigo);
        await VerificarVersion(id);
        var texto = "Cancelada por el cliente" + (string.IsNullOrWhiteSpace(motivo) ? "." : ": " + motivo.Trim());
        var anterior = c.Estado;
        // Se escribe solo si sigue en el mismo estado y sin pedido: si Ventas la confirmó en ese momento, no se cancela.
        var cambiadas = await db.Cotizaciones
            .Where(x => x.Id == id && x.Estado == anterior && !db.Pedidos.Any(p => p.CotizacionId == id))
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.Estado, EstadoCotizacion.CANCELADA).SetProperty(x => x.MotivoRespuesta, texto));
        if (cambiadas == 0)
            throw new ReglaException("CONFLICTO_CONCURRENTE", "La chanchería acaba de cambiar esta cotización. Actualiza la página.");
        db.Entry(c).State = EntityState.Detached;
        auditoria.Registrar("CANCELAR_SOLICITUD", "Cotizacion", id);
        return true;
    });
    public Task<Guid> NuevaVersion(Guid id, DateTime hasta) => unidad.Ejecutar(async () =>
    {
        var anterior = await Obtener(id);
        Validar.NoEliminado(anterior, $"La cotización {anterior.Codigo}", "id");
        await VerificarVersion(id);
        if (anterior.Pedido is not null || anterior.Estado is EstadoCotizacion.BORRADOR or EstadoCotizacion.CANCELADA)
            throw new ReglaException("VERSION_NO_PERMITIDA", "Edita el borrador o crea una cotización independiente para un pedido ya confirmado.").ConDetalle("Id", null, "Cotización " + anterior.Codigo);
        hasta = Consultas.Utc(hasta);
        if (hasta <= DateTime.UtcNow)
            throw new ReglaException("VIGENCIA_INVALIDA", "Indica una vigencia futura.", 400).ConDetalle("VigenteHasta", null, "Cotización " + anterior.Codigo);
        var c = new Cotizacion
        {
            Codigo = await codigos.SiguienteAsync("COT"),
            Version = anterior.Version + 1,
            CotizacionOrigenId = id,
            ClienteId = anterior.ClienteId,
            Cupon = anterior.Cupon,
            Canal = anterior.Canal,
            Fecha = DateTime.UtcNow,
            VigenteHasta = hasta,
            Detalles = anterior.Detalles.Select(d => new DetalleCotizacion
            {
                ProductoId = d.ProductoId,
                Cantidad = d.Cantidad,
                Unidad = d.Unidad,
                PrecioUnitario = d.PrecioUnitario,
                Subtotal = d.Subtotal
            })
                    .ToList()
        };
        db.Cotizaciones.Add(c);
        auditoria.Registrar("NUEVA_VERSION", "Cotizacion", c.Id);
        return c.Id;
    });
    /// <summary>
    /// Cotización: un borrador (o una solicitud del portal) sin versiones ni pedido se borra junto con sus productos. Una
    /// presentada, rechazada, vencida o aceptada sin pedido vigente va a la papelera: es parte del historial con el cliente.
    /// Con un pedido vigente no se elimina: COTIZACION_CON_PEDIDO (cancelar primero el pedido).
    /// </summary>
    public Task<EliminacionRespuesta> Eliminar(Guid id, string? motivo) => unidad.Ejecutar(async () =>
    {
        var c = await Obtener(id);
        if (c.Pedido is not null && c.Pedido.EstadoComercial is not (EstadoComercial.CANCELADO or EstadoComercial.CERRADO))
            throw new ReglaException("COTIZACION_CON_PEDIDO",
                $"La cotización {c.Codigo} originó el pedido {c.Pedido.Codigo}, que sigue vigente. Cancela o cierra primero el pedido.",
                409, new { campo = "id", valor = c.Codigo, motivo = "Pedido " + c.Pedido.Codigo });
        var vinculos = ServicioEliminacion.Vinculos(
            (c.Estado != EstadoCotizacion.BORRADOR, "respuesta del cliente"),
            (await db.Cotizaciones.AnyAsync(x => x.CotizacionOrigenId == id), "versiones"),
            (c.Pedido is not null, "pedido"));
        return eliminacion.Eliminar(c, "Cotizacion", id, motivo, vinculos, c.Detalles);
    });
    public async Task VerificarVersion(Guid id)
    {
        if (await db.Cotizaciones.AnyAsync(x => x.CotizacionOrigenId == id))
            throw new ReglaException("VERSION_SUPERADA", "Existe una versión más reciente; utiliza esa cotización.").ConDetalle("Id", null, "Cotización seleccionada");
    }
}
