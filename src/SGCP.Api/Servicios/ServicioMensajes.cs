using Microsoft.EntityFrameworkCore;
using SGCP.Api.Comun;
using SGCP.Api.Contratos.Peticiones;
using SGCP.Api.Datos;
using SGCP.Api.Dominio.Entidades;
using SGCP.Api.Dominio.Enumeraciones;
using SGCP.Api.Seguridad;

namespace SGCP.Api.Servicios;

/// <summary>Un mensaje que falta enviar, con el texto ya armado y el enlace de WhatsApp (null si el teléfono no sirve).</summary>
public record PendienteMensaje(string Clave, string Tipo, string Referencia, Guid? ClienteId, string Cliente, string Telefono, string Detalle,
    DateTime Desde, string Mensaje, string? EnlaceWhatsApp, DateTime? UltimoEnvio, string Ir);

/// <summary>
/// Sprint 6 · «Por avisar»: a qué clientes les falta un mensaje (un pedido listo o en camino, un cobro vencido o por vencer,
/// un producto que volvió, su descuento de cliente fidelizado). Al enviar (o quitar de la lista) queda registrado y no vuelve
/// a aparecer; los cobros vuelven a la lista a los 7 días y el descuento de fidelidad a los 90.
/// </summary>
public class ServicioMensajes(SgcpContext db, UnidadTrabajo unidad, ActorActual actor, ServicioPlantillas plantillas, ServicioFinanzas finanzas,
    ServicioFidelidad fidelidad, ServicioAtencionClientes atencion, IConfiguration config, TimeProvider reloj)
{
    public const string Enlace = "ENLACE", Omitido = "OMITIDO";
    private DateTime Ahora => reloj.GetUtcNow().UtcDateTime;
    private string UrlWeb => (config["Recuperacion:UrlWeb"] ?? "http://localhost:5080").TrimEnd('/');

    public Task<MensajeEnviado> Registrar(MensajeEnviadoPeticion p) => unidad.Ejecutar(async () =>
    {
        if (actor.Comprador)
            throw new ReglaException("SIN_PERMISO", "El registro de mensajes es del personal.", 403);
        ServicioPlantillas.Definicion(p.Clave);
        var referencia = (p.Referencia ?? "").Trim();
        if (referencia.Length is 0 or > 80)
            throw ReglaException.EnCampo("REFERENCIA_INVALIDA", "Falta de qué se avisó.", "Referencia");
        // Un doble clic o el mismo aviso desde dos pantallas no se registra dos veces.
        var reciente = Ahora.AddMinutes(-2);
        var previo = await db.MensajesEnviados.FirstOrDefaultAsync(x => x.Clave == p.Clave && x.Referencia == referencia && x.EnviadoEn >= reciente);
        if (previo is not null)
            return previo;
        var m = new MensajeEnviado
        {
            Clave = p.Clave, Referencia = referencia, ClienteId = p.ClienteId, Canal = p.Omitido ? Omitido : Enlace, EnviadoEn = Ahora, EnviadoPorId = actor.Id
        };
        db.MensajesEnviados.Add(m);
        // Avisar que volvió el producto es marcar el aviso como avisado (si quien envía puede marcarlo).
        if (p.Clave == "PRODUCTO_VOLVIO" && Guid.TryParse(referencia, out var aviso) && actor.Tiene("clientes.administrar"))
        {
            try { await atencion.MarcarAvisado(aviso); }
            catch (ReglaException) { }
        }
        return m;
    });

    public async Task<IReadOnlyList<PendienteMensaje>> Pendientes()
    {
        var ahora = Ahora;
        var enviados = await db.MensajesEnviados.AsNoTracking().Where(x => x.EnviadoEn >= ahora.AddDays(-90))
            .GroupBy(x => new { x.Clave, x.Referencia }).Select(g => new { g.Key.Clave, g.Key.Referencia, Ultimo = g.Max(x => x.EnviadoEn) })
            .ToListAsync();
        var ultimo = enviados.ToDictionary(x => (x.Clave, x.Referencia), x => x.Ultimo);
        DateTime? Ultimo(string clave, string referencia) => ultimo.TryGetValue((clave, referencia), out var f) ? f : null;
        var lista = new List<(int Orden, PendienteMensaje Item)>();
        string? WhatsApp(string telefono, string mensaje) => ServicioFinanzas.TelefonoWhatsApp(telefono) is { } t ? $"https://wa.me/{t}?text={Uri.EscapeDataString(mensaje)}" : null;

        // 1. Cobros vencidos o que vencen en 3 días: vuelven a la lista si no se recordó en 7 días.
        foreach (var r in await finanzas.Recordatorios(3))
        {
            var envio = Ultimo(r.Estado == "VENCIDO" ? "COBRO_VENCIDO" : "COBRO_POR_VENCER", r.PedidoId.ToString())
                ?? Ultimo(r.Estado == "VENCIDO" ? "COBRO_POR_VENCER" : "COBRO_VENCIDO", r.PedidoId.ToString());
            if (envio is { } e && e >= ahora.AddDays(-7))
                continue;
            var vencido = r.Estado == "VENCIDO";
            lista.Add((vencido ? 0 : 3, new PendienteMensaje(vencido ? "COBRO_VENCIDO" : "COBRO_POR_VENCER", vencido ? "Cobro vencido" : "Cobro por vencer",
                r.PedidoId.ToString(), r.ClienteId, r.Cliente, r.Telefono,
                $"{r.Pedido} · saldo Bs {ServicioPlantillas.Dinero(r.Saldo)} · " + (vencido ? $"venció hace {r.DiasVencido} días" : "vence el " + HoraBolivia.Local(r.Vencimiento).ToString("dd/MM")),
                r.Vencimiento, r.Mensaje, r.EnlaceWhatsApp, envio, "/Pedidos/Detalle/" + r.PedidoId)));
        }

        // 2. Pedidos listos para recoger, por salir o en camino en los últimos 3 días, sin aviso de ese paso.
        var desde = ahora.AddDays(-3);
        var entregas = await (from e in db.Entregas.AsNoTracking()
                              join p in db.Pedidos.AsNoTracking() on e.PedidoId equals p.Id
                              join c in db.Clientes.AsNoTracking() on p.ClienteId equals c.Id
                              where e.EliminadoEn == null && p.EliminadoEn == null && p.CodigoSeguimiento != null && p.EstadoComercial != EstadoComercial.CANCELADO
                                    && ((e.Estado == EstadoEntrega.PREPARADA && e.PreparadaEn >= desde) || (e.Estado == EstadoEntrega.DESPACHADA && e.DespachadaEn >= desde))
                              select new { e.Id, e.Estado, e.Modalidad, e.PreparadaEn, e.DespachadaEn, PedidoId = p.Id, p.Codigo, p.CodigoSeguimiento, ClienteId = c.Id, c.Nombre, c.Telefono })
            .ToListAsync();
        var textoPedido = await plantillas.Texto("PEDIDO_ESTADO");
        foreach (var e in entregas)
        {
            var referencia = $"{e.Id}:{e.Estado}";
            if (Ultimo("PEDIDO_ESTADO", referencia) is not null)
                continue;
            var (tipo, estado) = e.Estado == EstadoEntrega.DESPACHADA ? ("Pedido en camino", "ya va en camino.")
                : e.Modalidad == ModalidadEntrega.RETIRO_LOCAL ? ("Pedido listo para recoger", "está listo: puedes pasar a recogerlo por el local.")
                : ("Pedido listo", "está listo y sale pronto a reparto.");
            var mensaje = ServicioPlantillas.Aplicar(textoPedido, new Dictionary<string, string>
            {
                ["cliente"] = e.Nombre, ["pedido"] = e.Codigo, ["estado"] = estado, ["enlace"] = UrlWeb + "/Seguimiento/" + e.CodigoSeguimiento,
                ["codigo"] = Comun.CodigoSeguimiento.Mostrar(e.CodigoSeguimiento!)
            });
            lista.Add((1, new PendienteMensaje("PEDIDO_ESTADO", tipo, referencia, e.ClienteId, e.Nombre, e.Telefono, e.Codigo,
                (e.Estado == EstadoEntrega.DESPACHADA ? e.DespachadaEn : e.PreparadaEn) ?? ahora, mensaje, WhatsApp(e.Telefono, mensaje), null, "/Pedidos/Detalle/" + e.PedidoId)));
        }

        // 3. Volvió lo que esperaban: avisos sin marcar cuyo producto ya está disponible.
        var textoVolvio = await plantillas.Texto("PRODUCTO_VOLVIO");
        foreach (var a in (await atencion.Avisos(true, false)).Where(x => x.DisponibleAhora))
        {
            if (Ultimo("PRODUCTO_VOLVIO", a.Id.ToString()) is not null)
                continue;
            var mensaje = ServicioPlantillas.Aplicar(textoVolvio, new Dictionary<string, string>
                { ["cliente"] = a.Cliente, ["producto"] = a.Producto, ["enlace"] = UrlWeb + "/p/" + a.ProductoId });
            lista.Add((2, new PendienteMensaje("PRODUCTO_VOLVIO", "Volvió lo que esperaba", a.Id.ToString(), a.ClienteId, a.Cliente, a.Telefono,
                a.Producto, a.CreadoEn, mensaje, WhatsApp(a.Telefono, mensaje), null, "/Avisos")));
        }

        // 4. Clientes fidelizados que todavía no saben su descuento (o no se les recordó en 90 días).
        var regla = await fidelidad.Configuracion();
        if (regla.Activa && regla.Porcentaje > 0)
        {
            var textoFiel = await plantillas.Texto("FIDELIDAD");
            foreach (var c in (await fidelidad.Clientes()).Where(x => x.Elegible))
            {
                if (Ultimo("FIDELIDAD", c.ClienteId.ToString()) is not null)
                    continue;
                var mensaje = ServicioPlantillas.Aplicar(textoFiel, new Dictionary<string, string>
                    { ["cliente"] = c.Cliente, ["porcentaje"] = regla.Porcentaje.ToString("0.##") });
                lista.Add((4, new PendienteMensaje("FIDELIDAD", "Descuento de cliente fidelizado", c.ClienteId.ToString(), c.ClienteId, c.Cliente, c.Telefono,
                    $"{c.Pedidos} pedidos · " + (c.MesesAntiguedad switch { 0 => "cliente desde este mes", 1 => "cliente hace 1 mes", var n => $"cliente hace {n} meses" }), c.ClienteDesde, mensaje, WhatsApp(c.Telefono, mensaje), null, "/Clientes/Detalle/" + c.ClienteId)));
            }
        }
        // Ofertas y cupones vigentes, a los clientes que aceptaron recibirlas (una vez por oferta y cliente).
        var promociones = (await db.Promociones.AsNoTracking().Include(x => x.Producto)
                .Where(x => x.Activa && x.Desde <= ahora && x.Hasta >= ahora).OrderByDescending(x => x.Desde).Take(10).ToListAsync())
            .Where(x => x.VigenteEn(ahora)).ToList();
        if (promociones.Count > 0)
        {
            var interesados = await db.Clientes.AsNoTracking().Vigentes().Where(x => x.Activo && x.RecibeOfertas && x.Telefono != "")
                .OrderBy(x => x.Nombre).Select(x => new { x.Id, x.Nombre, x.Telefono, x.RecibeOfertasDesde }).Take(200).ToListAsync();
            var textoOferta = await plantillas.Texto("OFERTA_NUEVA");
            var cultura = System.Globalization.CultureInfo.GetCultureInfo("es-BO");
            var agregadas = 0;
            foreach (var pr in promociones)
            {
                var porcentaje = pr.Porcentaje.ToString("0.##", cultura);
                var (oferta, enlace, tipo) = pr.Tipo == TipoPromocion.CUPON
                    ? ($"con el cupón {pr.Codigo} tienes {porcentaje} % de descuento en todo tu pedido", $"{UrlWeb}/Cotizaciones/Solicitar?cupon={Uri.EscapeDataString(pr.Codigo ?? "")}", "Cupón " + pr.Codigo)
                    : ($"tenemos {pr.Producto?.Nombre} con {porcentaje} % de descuento", $"{UrlWeb}/p/{pr.ProductoId}", $"Oferta: {pr.Producto?.Nombre} −{porcentaje} %");
                var hasta = HoraBolivia.Local(pr.Hasta).ToString("dd/MM/yyyy");
                foreach (var c in interesados)
                {
                    if (agregadas >= 100)
                        break;
                    var referencia = $"{pr.Id:N}:{c.Id:N}";
                    if (Ultimo("OFERTA_NUEVA", referencia) is not null)
                        continue;
                    var mensaje = ServicioPlantillas.Aplicar(textoOferta, new Dictionary<string, string>
                        { ["cliente"] = c.Nombre, ["oferta"] = oferta, ["hasta"] = hasta, ["enlace"] = enlace });
                    lista.Add((5, new PendienteMensaje("OFERTA_NUEVA", tipo, referencia, c.Id, c.Nombre, c.Telefono,
                        "Aceptó recibir ofertas" + (c.RecibeOfertasDesde is DateTime d ? " el " + HoraBolivia.Local(d).ToString("dd/MM/yyyy") : ""),
                        pr.Desde, mensaje, WhatsApp(c.Telefono, mensaje), null, "/Promociones")));
                    agregadas++;
                }
            }
        }
        return lista.OrderBy(x => x.Orden).ThenBy(x => x.Item.Desde).Select(x => x.Item).ToList();
    }
}
