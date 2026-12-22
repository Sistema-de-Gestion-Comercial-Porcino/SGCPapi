using Microsoft.EntityFrameworkCore;
using SGCP.Api.Comun;
using SGCP.Api.Contratos.Peticiones;
using SGCP.Api.Datos;
using SGCP.Api.Dominio.Entidades;
using SGCP.Api.Dominio.Enumeraciones;
using SGCP.Api.Seguridad;

namespace SGCP.Api.Servicios;

public record PromocionRespuesta(Guid Id, TipoPromocion Tipo, string Nombre, string? Codigo, Guid? ProductoId, string? Producto, decimal Porcentaje,
    DateTime Desde, DateTime Hasta, int? UsosMaximos, int Usos, bool Activa, bool Vigente);
/// <summary>Oferta vigente de un producto, para la tienda.</summary>
public record OfertaVigente(decimal Porcentaje, DateTime Hasta, string Nombre);
/// <summary>El cupón que escribió el cliente, si vale hoy.</summary>
public record CuponValido(string Codigo, string Nombre, decimal Porcentaje, DateTime Hasta);
/// <summary>Qué descuento quedó en el pedido: NINGUNO, FIDELIDAD, OFERTAS o CUPON, y por cuánto.</summary>
public record DescuentoPedido(string Tipo, decimal Importe, string Detalle);

/// <summary>
/// Sprint 6 · Ofertas y cupones. Un pedido lleva un solo descuento: al confirmarlo se calcula cuánto le descontaría la
/// fidelización, la suma de las ofertas de sus productos y el cupón que pidió, y se aplica el mayor. Es un cargo de ajuste
/// negativo, como el de fidelización, que se recalcula cuando cambia lo que se cobra (peso real, ajuste del pedido).
/// </summary>
public class ServicioPromociones(SgcpContext db, UnidadTrabajo unidad, ActorActual actor, ServicioAuditoria auditoria, ServicioFidelidad fidelidad,
    TimeProvider reloj)
{
    public const string Marca = "PROMOCION";
    private DateTime Ahora => reloj.GetUtcNow().UtcDateTime;

    public static string NormalizarCodigo(string? codigo) => (codigo ?? "").Trim().ToUpperInvariant();

    public async Task<IReadOnlyList<PromocionRespuesta>> Listar(bool soloVigentes)
    {
        var ahora = Ahora;
        var q = db.Promociones.AsNoTracking();
        if (soloVigentes)
            q = q.Where(x => x.Activa && x.Hasta >= ahora);
        var filas = await q.OrderByDescending(x => x.Activa).ThenBy(x => x.Hasta)
            .Select(x => new { P = x, Producto = x.Producto != null ? x.Producto.Nombre : null }).ToListAsync();
        return filas.Select(x => Respuesta(x.P, x.Producto, ahora)).ToList();
    }

    private static PromocionRespuesta Respuesta(Promocion p, string? producto, DateTime ahora) =>
        new(p.Id, p.Tipo, p.Nombre, p.Codigo, p.ProductoId, producto, p.Porcentaje, p.Desde, p.Hasta, p.UsosMaximos, p.Usos, p.Activa, p.VigenteEn(ahora));

    public Task<Guid> Guardar(Guid? id, PromocionPeticion p) => unidad.Ejecutar(async () =>
    {
        var desde = Consultas.Utc(p.Desde);
        var hasta = Consultas.Utc(p.Hasta);
        if (hasta <= desde)
            throw ReglaException.EnCampo("FECHAS_INVALIDAS", "La promoción debe terminar después de empezar.", "Hasta", p.Hasta);
        if (p.Porcentaje is < 1 or > 90 || p.Porcentaje != decimal.Round(p.Porcentaje, 2))
            throw ReglaException.EnCampo("PORCENTAJE_INVALIDO", "El descuento va de 1 % a 90 %, con hasta dos decimales.", "Porcentaje", p.Porcentaje);
        var codigo = NormalizarCodigo(p.Codigo);
        if (p.Tipo == TipoPromocion.CUPON)
        {
            if (!System.Text.RegularExpressions.Regex.IsMatch(codigo, "^[A-Z0-9-]{4,30}$"))
                throw ReglaException.EnCampo("CODIGO_INVALIDO", "El código del cupón lleva de 4 a 30 letras, números o guiones, sin espacios.", "Codigo", p.Codigo);
            if (await db.Promociones.AnyAsync(x => x.Codigo == codigo && x.Id != id))
                throw ReglaException.EnCampo("CODIGO_REPETIDO", $"Ya existe un cupón «{codigo}».", "Codigo", codigo, 409);
        }
        else
        {
            if (p.ProductoId is not Guid producto || !await db.Productos.AnyAsync(x => x.Id == producto && x.Activo))
                throw ReglaException.EnCampo("PRODUCTO_REQUERIDO", "Elige el producto activo de la oferta.", "ProductoId", p.ProductoId);
        }
        var promo = id is null ? new Promocion { CreadaEn = Ahora, CreadaPorId = actor.Id }
            : await db.Promociones.FindAsync(id.Value) ?? throw new ReglaException("NO_ENCONTRADO", "Promoción no encontrada.", 404);
        // Sprint 6: un descuento que deja productos en su costo o por debajo se confirma (antes se podía crear un cupón del
        // 90 % sin aviso). Solo al crear, al subir el porcentaje o al cambiar el producto de la oferta.
        if (!p.ConfirmarMargenNoPositivo && (id is null || p.Porcentaje > promo.Porcentaje || p.ProductoId != promo.ProductoId))
            await AvisarMargen(p);
        if (id is not null && promo.Tipo != p.Tipo)
            throw ReglaException.EnCampo("TIPO_FIJO", "Una oferta no se convierte en cupón ni al revés; crea una nueva.", "Tipo", p.Tipo);
        promo.Tipo = p.Tipo;
        promo.Nombre = p.Nombre.Trim();
        promo.Codigo = p.Tipo == TipoPromocion.CUPON ? codigo : null;
        promo.ProductoId = p.Tipo == TipoPromocion.OFERTA ? p.ProductoId : null;
        promo.Porcentaje = p.Porcentaje;
        promo.Desde = desde;
        promo.Hasta = hasta;
        promo.UsosMaximos = p.Tipo == TipoPromocion.CUPON ? p.UsosMaximos : null;
        if (id is null)
            db.Promociones.Add(promo);
        auditoria.Registrar(id is null ? "CREAR" : "EDITAR", "Promocion", promo.Id);
        return promo.Id;
    });

    /// <summary>Productos que, con este descuento, se venderían en su costo o por debajo (con el precio vigente).</summary>
    public async Task<List<(string Producto, decimal Precio, decimal Costo)>> BajoCosto(TipoPromocion tipo, Guid? productoId, decimal porcentaje)
    {
        var ahora = Ahora;
        var precios = await db.PreciosProducto.AsNoTracking().Vigentes()
            .Where(x => x.VigenteDesde <= ahora && (x.VigenteHasta == null || x.VigenteHasta > ahora) && x.Producto.Activo
                && (tipo == TipoPromocion.CUPON || x.ProductoId == productoId))
            .Select(x => new { x.ProductoId, x.Producto.Nombre, x.PrecioVenta, x.CostoReferencia, x.VigenteDesde }).ToListAsync();
        return precios.GroupBy(x => x.ProductoId).Select(g => g.OrderByDescending(x => x.VigenteDesde).First())
            // Solo los que el descuento deja sin ganancia: un precio que ya estaba en su costo (confirmado aparte) no cuenta.
            .Where(x => x.PrecioVenta > x.CostoReferencia)
            .Select(x => (x.Nombre, Precio: Consultas.Dinero(x.PrecioVenta * (100 - porcentaje) / 100), Costo: x.CostoReferencia))
            .Where(x => x.Precio <= x.Costo).OrderBy(x => x.Nombre).ToList();
    }

    private async Task AvisarMargen(PromocionPeticion p)
    {
        var bajo = await BajoCosto(p.Tipo, p.ProductoId, p.Porcentaje);
        if (bajo.Count == 0)
            return;
        var es = System.Globalization.CultureInfo.GetCultureInfo("es-BO");
        var lista = string.Join("; ", bajo.Take(4).Select(x => $"{x.Producto} quedaría en Bs {x.Precio.ToString("N2", es)} con costo Bs {x.Costo.ToString("N2", es)}"))
            + (bajo.Count > 4 ? $"; y {bajo.Count - 4} más" : "");
        var que = p.Tipo == TipoPromocion.CUPON ? "este cupón" : "esta oferta";
        throw ReglaException.EnCampo("CONFIRMAR_MARGEN",
            $"Con {p.Porcentaje:0.##} % de descuento, {que} vende sin ganancia: {lista}. Si igual quieres hacerlo, confírmalo.",
            "ConfirmarMargenNoPositivo", p.Porcentaje, 409);
    }

    public Task<bool> CambiarEstado(Guid id, bool activa) => unidad.Ejecutar(async () =>
    {
        var promo = await db.Promociones.FindAsync(id) ?? throw new ReglaException("NO_ENCONTRADO", "Promoción no encontrada.", 404);
        promo.Activa = activa;
        auditoria.Registrar(activa ? "ACTIVAR" : "DESACTIVAR", "Promocion", id);
        return true;
    });

    /// <summary>La mejor oferta vigente de cada producto.</summary>
    public async Task<Dictionary<Guid, OfertaVigente>> Ofertas(IEnumerable<Guid>? productos = null)
    {
        var ahora = Ahora;
        var q = db.Promociones.AsNoTracking().Where(x => x.Tipo == TipoPromocion.OFERTA && x.Activa && x.Desde <= ahora && x.Hasta >= ahora && x.ProductoId != null);
        if (productos is not null)
        {
            var ids = productos.Distinct().ToList();
            q = q.Where(x => ids.Contains(x.ProductoId!.Value));
        }
        return (await q.Select(x => new { ProductoId = x.ProductoId!.Value, x.Porcentaje, x.Hasta, x.Nombre }).ToListAsync())
            .GroupBy(x => x.ProductoId)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(x => x.Porcentaje).ThenBy(x => x.Hasta).Select(x => new OfertaVigente(x.Porcentaje, x.Hasta, x.Nombre)).First());
    }

    /// <summary>El cupón si vale hoy; null si no existe, está desactivado, fuera de fechas o sin usos.</summary>
    public async Task<Promocion?> BuscarCupon(string? codigo)
    {
        var c = NormalizarCodigo(codigo);
        if (c.Length == 0)
            return null;
        var promo = await db.Promociones.SingleOrDefaultAsync(x => x.Codigo == c && x.Tipo == TipoPromocion.CUPON);
        return promo is not null && promo.VigenteEn(Ahora) ? promo : null;
    }

    /// <summary>Para guardar en la solicitud: "" si no se escribió nada; el código si vale; si no, rechaza.</summary>
    public async Task<string> ValidarCupon(string? codigo, string campo = "Cupon")
    {
        var c = NormalizarCodigo(codigo);
        if (c.Length == 0)
            return "";
        _ = await BuscarCupon(c) ?? throw ReglaException.EnCampo("CUPON_INVALIDO", $"El cupón «{c}» no existe, ya venció o se agotó.", campo, c, 409);
        return c;
    }

    /// <summary>
    /// Al confirmar el pedido (sus cargos de productos ya existen): calcula fidelización, ofertas y cupón, y aplica solo el mayor.
    /// Con empate gana la fidelización y luego el cupón (el cliente no gasta su cupón si no le hace falta).
    /// </summary>
    public async Task<DescuentoPedido> Aplicar(Pedido pedido, string? cupon)
    {
        await db.SaveChangesAsync();
        var detalles = await db.DetallesPedido.Where(x => x.PedidoId == pedido.Id).ToListAsync();
        var cargos = await db.Cargos.Where(x => x.PedidoId == pedido.Id && x.Tipo == TipoCargo.PRODUCTO && !x.Anulado && x.EliminadoEn == null)
            .Select(x => new { x.DetallePedidoId, x.Importe }).ToListAsync();
        var productos = cargos.Sum(x => x.Importe);
        if (productos <= 0)
            return new("NINGUNO", 0, "");

        var porcentajeFiel = await fidelidad.PorcentajeElegible(pedido);
        var porFidelidad = Consultas.Dinero(productos * porcentajeFiel / 100);
        var ofertas = await Ofertas(detalles.Select(x => x.ProductoId));
        decimal PorcentajeOferta(Guid? detalle) =>
            detalles.FirstOrDefault(d => d.Id == detalle) is { } d && ofertas.TryGetValue(d.ProductoId, out var o) ? o.Porcentaje : 0;
        var porOfertas = cargos.Sum(x => Consultas.Dinero(x.Importe * PorcentajeOferta(x.DetallePedidoId) / 100));
        var promoCupon = await BuscarCupon(cupon);
        var porCupon = promoCupon is null ? 0 : Consultas.Dinero(productos * promoCupon.Porcentaje / 100);

        if (porFidelidad <= 0 && porOfertas <= 0 && porCupon <= 0)
            return new("NINGUNO", 0, promoCupon is null && NormalizarCodigo(cupon).Length > 0 ? $"El cupón {NormalizarCodigo(cupon)} ya no vale." : "");
        if (porFidelidad >= porOfertas && porFidelidad >= porCupon)
        {
            await fidelidad.Aplicar(pedido);
            return new("FIDELIDAD", porFidelidad, $"Fidelización {porcentajeFiel:0.##} %");
        }
        if (porCupon >= porOfertas)
        {
            pedido.CuponId = promoCupon!.Id;
            pedido.DescuentoCupon = promoCupon.Porcentaje;
            promoCupon.Usos++;
            await Recalcular(pedido.Id);
            auditoria.Registrar($"CUPON {promoCupon.Codigo} {promoCupon.Porcentaje:0.##} %", "Pedido", pedido.Id);
            return new("CUPON", porCupon, $"Cupón {promoCupon.Codigo} ({promoCupon.Porcentaje:0.##} %)");
        }
        foreach (var d in detalles)
            d.DescuentoOferta = ofertas.TryGetValue(d.ProductoId, out var o) ? o.Porcentaje : 0;
        await Recalcular(pedido.Id);
        auditoria.Registrar("OFERTAS", "Pedido", pedido.Id);
        return new("OFERTAS", porOfertas, "Ofertas de sus productos");
    }

    /// <summary>Deja el cargo de la promoción en lo que corresponde a los productos vigentes del pedido. Sin productos, lo anula.</summary>
    public async Task Recalcular(Guid pedidoId)
    {
        var pedido = await db.Pedidos.FindAsync(pedidoId);
        if (pedido is null)
            return;
        var detalles = await db.DetallesPedido.Where(x => x.PedidoId == pedidoId).ToListAsync();
        if (pedido.DescuentoCupon <= 0 && detalles.All(x => x.DescuentoOferta <= 0))
            return;
        await db.SaveChangesAsync();
        // Se filtran en memoria: un cargo anulado o cambiado en esta operación todavía no está guardado.
        var cargos = await db.Cargos.Where(x => x.PedidoId == pedidoId && (x.Tipo == TipoCargo.PRODUCTO || x.Tipo == TipoCargo.AJUSTE)).ToListAsync();
        var vigentes = cargos.Where(x => x.Tipo == TipoCargo.PRODUCTO && !x.Anulado && x.EliminadoEn == null).ToList();
        var descuento = pedido.DescuentoCupon > 0
            ? Consultas.Dinero(vigentes.Sum(x => x.Importe) * pedido.DescuentoCupon / 100)
            : vigentes.Sum(x => Consultas.Dinero(x.Importe * (detalles.FirstOrDefault(d => d.Id == x.DetallePedidoId)?.DescuentoOferta ?? 0) / 100));
        var cargo = cargos.SingleOrDefault(x => x.Tipo == TipoCargo.AJUSTE && x.AcuerdoServicio == Marca && !x.Anulado && x.EliminadoEn == null);
        if (descuento <= 0)
        {
            if (cargo is not null)
            {
                cargo.Anulado = true;
                cargo.MotivoAnulacion = "El pedido ya no tiene productos que descontar.";
            }
            return;
        }
        if (cargo is null)
        {
            var codigo = await db.Pedidos.Where(x => x.Id == pedidoId).Select(x => x.Codigo).SingleAsync();
            var cupon = pedido.CuponId is Guid id ? await db.Promociones.Where(x => x.Id == id).Select(x => x.Codigo).SingleOrDefaultAsync() : null;
            db.Cargos.Add(new Cargo
            {
                PedidoId = pedidoId,
                Tipo = TipoCargo.AJUSTE,
                Concepto = pedido.DescuentoCupon > 0 ? $"Cupón {cupon} ({pedido.DescuentoCupon:0.##} %) · pedido {codigo}" : $"Ofertas · pedido {codigo}",
                AcuerdoServicio = Marca,
                Importe = -descuento,
                Fecha = DateTime.UtcNow,
                PrestadoEn = DateTime.UtcNow
            });
        }
        else
            cargo.Importe = -descuento;
    }
}
