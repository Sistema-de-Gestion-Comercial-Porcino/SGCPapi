using Microsoft.EntityFrameworkCore;
using SGCP.Api.Comun;
using SGCP.Api.Contratos.Respuestas;
using SGCP.Api.Datos;
using SGCP.Api.Dominio;
using SGCP.Api.Dominio.Entidades;
namespace SGCP.Api.Servicios;

/// <summary>
/// La papelera reúne los registros eliminados de forma lógica (los que tenían historial y no se podían borrar de la
/// base). Cada tipo dice cómo se muestra: un código para reconocerlo, una descripción y, si la tiene, un importe.
/// Restaurar quita la marca de eliminado y nada más: un pago o un cargo anulado sigue anulado, y lo que se desactivó al
/// eliminarlo sigue inactivo hasta que alguien lo active desde su ficha.
/// </summary>
public class ServicioPapelera(SgcpContext db, UnidadTrabajo unidad, ServicioAuditoria auditoria)
{
    /// <summary>Fila tal como sale de la base; el nombre de quien eliminó se completa después.</summary>
    private sealed class Fila
    {
        public Guid Id { get; set; }
        public string? Codigo { get; set; }
        public string? Detalle { get; set; }
        public decimal? Importe { get; set; }
        public DateTime EliminadoEn { get; set; }
        public Guid? EliminadoPorId { get; set; }
        public string Motivo { get; set; } = "";
        /// <summary>Su titular borró la cuenta: los datos personales ya no existen y no se restaura.</summary>
        public bool Borrado { get; set; }
    }

    private sealed record Tipo(string Clave, string Etiqueta, Func<SgcpContext, IQueryable<Fila>> Listar);

    private static IQueryable<T> Eliminados<T>(DbSet<T> set) where T : class, IEliminable => set.AsNoTracking().Where(x => x.EliminadoEn != null);

    private static readonly Tipo[] Tipos =
    [
        new("Animal", "Animal", db => Eliminados(db.Animales).Select(x => new Fila { Id = x.Id, Codigo = x.Identificacion, Detalle = x.Procedencia,
            EliminadoEn = x.EliminadoEn!.Value, EliminadoPorId = x.EliminadoPorId, Motivo = x.MotivoEliminacion })),
        new("ControlSanitario", "Control sanitario", db => Eliminados(db.ControlesSanitarios).Select(x => new Fila { Id = x.Id,
            Codigo = db.Animales.Where(a => a.Id == x.AnimalId).Select(a => a.Identificacion).FirstOrDefault(), Detalle = x.Observacion,
            EliminadoEn = x.EliminadoEn!.Value, EliminadoPorId = x.EliminadoPorId, Motivo = x.MotivoEliminacion })),
        new("ClasificacionProducto", "Clasificación de producto", db => Eliminados(db.ClasificacionesProducto).Select(x => new Fila { Id = x.Id, Codigo = x.Codigo, Detalle = x.Nombre,
            EliminadoEn = x.EliminadoEn!.Value, EliminadoPorId = x.EliminadoPorId, Motivo = x.MotivoEliminacion })),
        new("Producto", "Producto", db => Eliminados(db.Productos).Select(x => new Fila { Id = x.Id, Codigo = x.Codigo, Detalle = x.Nombre,
            EliminadoEn = x.EliminadoEn!.Value, EliminadoPorId = x.EliminadoPorId, Motivo = x.MotivoEliminacion })),
        new("PrecioProducto", "Precio de producto", db => Eliminados(db.PreciosProducto).Select(x => new Fila { Id = x.Id,
            Codigo = db.Productos.Where(p => p.Id == x.ProductoId).Select(p => p.Codigo).FirstOrDefault(),
            Detalle = db.Productos.Where(p => p.Id == x.ProductoId).Select(p => p.Nombre).FirstOrDefault(), Importe = x.PrecioVenta,
            EliminadoEn = x.EliminadoEn!.Value, EliminadoPorId = x.EliminadoPorId, Motivo = x.MotivoEliminacion })),
        new("Cliente", "Cliente", db => Eliminados(db.Clientes).Select(x => new Fila { Id = x.Id, Codigo = x.IdentificacionFiscal, Detalle = x.Nombre,
            EliminadoEn = x.EliminadoEn!.Value, EliminadoPorId = x.EliminadoPorId, Motivo = x.MotivoEliminacion,
            Borrado = x.MotivoEliminacion == ServicioCuenta.MotivoClienteBorrado })),
        new("Usuario", "Usuario", db => Eliminados(db.Usuarios).Select(x => new Fila { Id = x.Id, Codigo = x.EliminadoPorId == x.Id ? "" : x.Login,
            Detalle = x.EliminadoPorId == x.Id ? "Cuenta eliminada por su titular" : x.Nombre,
            EliminadoEn = x.EliminadoEn!.Value, EliminadoPorId = x.EliminadoPorId, Motivo = x.MotivoEliminacion, Borrado = x.EliminadoPorId == x.Id })),
        new("Cotizacion", "Cotización", db => Eliminados(db.Cotizaciones).Select(x => new Fila { Id = x.Id, Codigo = x.Codigo,
            Detalle = db.Clientes.Where(c => c.Id == x.ClienteId).Select(c => c.Nombre).FirstOrDefault(),
            EliminadoEn = x.EliminadoEn!.Value, EliminadoPorId = x.EliminadoPorId, Motivo = x.MotivoEliminacion })),
        new("Pedido", "Pedido", db => Eliminados(db.Pedidos).Select(x => new Fila { Id = x.Id, Codigo = x.Codigo,
            Detalle = db.Clientes.Where(c => c.Id == x.ClienteId).Select(c => c.Nombre).FirstOrDefault(),
            EliminadoEn = x.EliminadoEn!.Value, EliminadoPorId = x.EliminadoPorId, Motivo = x.MotivoEliminacion })),
        new("Cargo", "Cargo", db => Eliminados(db.Cargos).Select(x => new Fila { Id = x.Id,
            Codigo = db.Pedidos.Where(p => p.Id == x.PedidoId).Select(p => p.Codigo).FirstOrDefault(), Detalle = x.Concepto, Importe = x.Importe,
            EliminadoEn = x.EliminadoEn!.Value, EliminadoPorId = x.EliminadoPorId, Motivo = x.MotivoEliminacion })),
        new("Pago", "Pago", db => Eliminados(db.Pagos).Select(x => new Fila { Id = x.Id, Codigo = x.ReferenciaUnica,
            Detalle = db.Clientes.Where(c => c.Id == x.ClienteId).Select(c => c.Nombre).FirstOrDefault(), Importe = x.Importe,
            EliminadoEn = x.EliminadoEn!.Value, EliminadoPorId = x.EliminadoPorId, Motivo = x.MotivoEliminacion })),
        new("Sena", "Seña", db => Eliminados(db.Senas).Select(x => new Fila { Id = x.Id,
            Codigo = db.Pagos.Where(p => p.Id == x.PagoId).Select(p => p.ReferenciaUnica).FirstOrDefault(),
            Detalle = db.Pedidos.Where(p => p.Id == x.PedidoId).Select(p => p.Codigo).FirstOrDefault(),
            Importe = db.Pagos.Where(p => p.Id == x.PagoId).Select(p => (decimal?)p.Importe).FirstOrDefault(),
            EliminadoEn = x.EliminadoEn!.Value, EliminadoPorId = x.EliminadoPorId, Motivo = x.MotivoEliminacion })),
        new("SeguimientoCobro", "Seguimiento de cobro", db => Eliminados(db.SeguimientosCobro).Select(x => new Fila { Id = x.Id,
            Codigo = db.Pedidos.Where(p => p.Id == db.CondicionesPago.Where(c => c.Id == x.CondicionPagoId).Select(c => c.PedidoId).FirstOrDefault())
                .Select(p => p.Codigo).FirstOrDefault(), Detalle = x.Resultado,
            EliminadoEn = x.EliminadoEn!.Value, EliminadoPorId = x.EliminadoPorId, Motivo = x.MotivoEliminacion })),
        new("OrdenProduccion", "Orden de producción", db => Eliminados(db.OrdenesProduccion).Select(x => new Fila { Id = x.Id, Codigo = x.Codigo,
            Detalle = db.Animales.Where(a => a.Id == x.AnimalId).Select(a => a.Identificacion).FirstOrDefault(),
            EliminadoEn = x.EliminadoEn!.Value, EliminadoPorId = x.EliminadoPorId, Motivo = x.MotivoEliminacion })),
        new("Lote", "Lote", db => Eliminados(db.Lotes).Select(x => new Fila { Id = x.Id, Codigo = x.Codigo,
            Detalle = db.Productos.Where(p => p.Id == x.ProductoId).Select(p => p.Nombre).FirstOrDefault(),
            EliminadoEn = x.EliminadoEn!.Value, EliminadoPorId = x.EliminadoPorId, Motivo = x.MotivoEliminacion })),
        new("Pesaje", "Pesaje", db => Eliminados(db.Pesajes).Select(x => new Fila { Id = x.Id,
            Codigo = db.Lotes.Where(l => l.Id == x.LoteId).Select(l => l.Codigo).FirstOrDefault(),
            Detalle = db.Productos.Where(p => p.Id == x.ProductoId).Select(p => p.Nombre).FirstOrDefault(),
            EliminadoEn = x.EliminadoEn!.Value, EliminadoPorId = x.EliminadoPorId, Motivo = x.MotivoEliminacion })),
        new("EntradaInventario", "Entrada a inventario", db => Eliminados(db.EntradasInventario).Select(x => new Fila { Id = x.Id,
            Codigo = db.Lotes.Where(l => l.Id == x.LoteId).Select(l => l.Codigo).FirstOrDefault(),
            Detalle = db.Productos.Where(p => p.Id == x.ProductoId).Select(p => p.Nombre).FirstOrDefault(),
            EliminadoEn = x.EliminadoEn!.Value, EliminadoPorId = x.EliminadoPorId, Motivo = x.MotivoEliminacion })),
        new("Reserva", "Reserva", db => Eliminados(db.Reservas).Select(x => new Fila { Id = x.Id,
            Codigo = db.Pedidos.Where(p => p.Id == db.DetallesPedido.Where(d => d.Id == x.DetallePedidoId).Select(d => d.PedidoId).FirstOrDefault())
                .Select(p => p.Codigo).FirstOrDefault(), Detalle = "Reserva de stock",
            EliminadoEn = x.EliminadoEn!.Value, EliminadoPorId = x.EliminadoPorId, Motivo = x.MotivoEliminacion })),
        new("ControlFrio", "Control de frío", db => Eliminados(db.ControlesFrio).Select(x => new Fila { Id = x.Id,
            Codigo = db.Lotes.Where(l => l.Id == x.LoteId).Select(l => l.Codigo).FirstOrDefault(), Detalle = x.Observacion,
            EliminadoEn = x.EliminadoEn!.Value, EliminadoPorId = x.EliminadoPorId, Motivo = x.MotivoEliminacion })),
        new("Incidencia", "Incidencia", db => Eliminados(db.Incidencias).Select(x => new Fila { Id = x.Id,
            Codigo = db.Lotes.Where(l => l.Id == x.LoteId).Select(l => l.Codigo).FirstOrDefault()
                ?? db.Animales.Where(a => a.Id == x.AnimalId).Select(a => a.Identificacion).FirstOrDefault(), Detalle = x.Motivo,
            EliminadoEn = x.EliminadoEn!.Value, EliminadoPorId = x.EliminadoPorId, Motivo = x.MotivoEliminacion })),
        new("Camara", "Cámara", db => Eliminados(db.Camaras).Select(x => new Fila { Id = x.Id, Codigo = x.Codigo, Detalle = x.Nombre,
            EliminadoEn = x.EliminadoEn!.Value, EliminadoPorId = x.EliminadoPorId, Motivo = x.MotivoEliminacion })),
        new("Transporte", "Transporte", db => Eliminados(db.Transportes).Select(x => new Fila { Id = x.Id, Codigo = x.Codigo, Detalle = x.Placa,
            EliminadoEn = x.EliminadoEn!.Value, EliminadoPorId = x.EliminadoPorId, Motivo = x.MotivoEliminacion })),
        new("Ruta", "Ruta", db => Eliminados(db.Rutas).Select(x => new Fila { Id = x.Id, Codigo = x.Codigo, Detalle = x.Zona,
            EliminadoEn = x.EliminadoEn!.Value, EliminadoPorId = x.EliminadoPorId, Motivo = x.MotivoEliminacion })),
        new("Entrega", "Entrega", db => Eliminados(db.Entregas).Select(x => new Fila { Id = x.Id,
            Codigo = db.Pedidos.Where(p => p.Id == x.PedidoId).Select(p => p.Codigo).FirstOrDefault(),
            Detalle = db.Clientes.Where(c => c.Id == db.Pedidos.Where(p => p.Id == x.PedidoId).Select(p => p.ClienteId).FirstOrDefault())
                .Select(c => c.Nombre).FirstOrDefault(),
            EliminadoEn = x.EliminadoEn!.Value, EliminadoPorId = x.EliminadoPorId, Motivo = x.MotivoEliminacion })),
    ];

    private static readonly Dictionary<string, Tipo> PorClave = Tipos.ToDictionary(t => t.Clave, StringComparer.OrdinalIgnoreCase);

    /// <summary>Los tipos que pueden estar en la papelera, para el filtro.</summary>
    public static IReadOnlyList<TipoPapeleraRespuesta> TiposDisponibles() => [.. Tipos.Select(t => new TipoPapeleraRespuesta(t.Clave, t.Etiqueta))];

    /// <summary>
    /// Lista lo eliminado, lo más reciente primero. <paramref name="tipo"/> limita a un tipo; <paramref name="busqueda"/>
    /// busca en el código, la descripción y el motivo, sin distinguir mayúsculas.
    /// </summary>
    public async Task<ResultadoPaginado<PapeleraElemento>> Listar(string? tipo, string? busqueda, int pagina, int tamano)
    {
        if (pagina < 1 || pagina > 100000 || !new[] { 10, 20, 50, 100 }.Contains(tamano))
            throw new ReglaException("PAGINACION_INVALIDA", "Usa una página positiva y tamaño 10, 20, 50 o 100.", 400);
        IEnumerable<Tipo> tipos = Tipos;
        if (!string.IsNullOrWhiteSpace(tipo))
            tipos = [Buscar(tipo)];
        var filas = new List<(Tipo Tipo, Fila Fila)>();
        foreach (var t in tipos)
            filas.AddRange((await t.Listar(db).ToListAsync()).Select(f => (t, f)));
        var ids = filas.Select(f => f.Fila.EliminadoPorId).OfType<Guid>().Distinct().ToList();
        var nombres = await db.Usuarios.AsNoTracking().Where(u => ids.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.Nombre);
        var texto = busqueda?.Trim();
        var elementos = filas
            .Select(f => new PapeleraElemento(f.Tipo.Clave, f.Tipo.Etiqueta, f.Fila.Id, f.Fila.Codigo ?? "", f.Fila.Detalle ?? "", f.Fila.Importe,
                f.Fila.EliminadoEn, f.Fila.EliminadoPorId,
                f.Fila.EliminadoPorId is Guid u && nombres.TryGetValue(u, out var n) ? (f.Fila.Borrado ? "Su titular" : n) : "", f.Fila.Motivo, !f.Fila.Borrado))
            .Where(e => string.IsNullOrEmpty(texto)
                || e.Codigo.Contains(texto, StringComparison.OrdinalIgnoreCase)
                || e.Descripcion.Contains(texto, StringComparison.OrdinalIgnoreCase)
                || e.Motivo.Contains(texto, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(e => e.EliminadoEn).ThenBy(e => e.Id)
            .ToList();
        return new([.. elementos.Skip((pagina - 1) * tamano).Take(tamano)], pagina, tamano, elementos.Count,
            (int)Math.Ceiling((double)elementos.Count / tamano));
    }

    /// <summary>
    /// Restaura un registro de la papelera. Se rechaza si otro registro vigente ya usa su código (CODIGO_EN_USO) o si el
    /// registro del que depende también está en la papelera (PADRE_ELIMINADO): primero se restaura ese.
    /// </summary>
    public Task<RestauracionRespuesta> Restaurar(string tipo, Guid id, string? motivo) => unidad.Ejecutar(async () =>
    {
        var t = Buscar(tipo);
        var texto = ServicioEliminacion.Motivo(motivo);
        var clase = typeof(IEliminable).Assembly.GetType("SGCP.Api.Dominio.Entidades." + t.Clave)!;
        var registro = await db.FindAsync(clase, id) as IEliminable
            ?? throw new ReglaException("NO_ENCONTRADO", $"No existe ese registro de {t.Etiqueta.ToLowerInvariant()}.", 404);
        if (registro.EliminadoEn is null)
            throw new ReglaException("REGISTRO_VIGENTE", $"Ese registro de {t.Etiqueta.ToLowerInvariant()} no está en la papelera.", 409);
        if (registro is Usuario { } borrado && borrado.EliminadoPorId == borrado.Id
            || registro is Cliente { MotivoEliminacion: ServicioCuenta.MotivoClienteBorrado })
            throw new ReglaException("DATOS_BORRADOS", "Esta cuenta la eliminó su titular y sus datos personales se borraron: no se puede restaurar. Si vuelve, crea una cuenta nueva.", 409);
        if (await Impedimento(registro) is var (codigo, mensaje, valor))
            throw new ReglaException(codigo, mensaje, 409, new { campo = "id", valor });
        registro.EliminadoEn = null;
        registro.EliminadoPorId = null;
        registro.MotivoEliminacion = "";
        auditoria.Registrar($"RESTAURAR: {texto}", t.Clave, id);
        return new RestauracionRespuesta(t.Clave, id, Aviso(registro));
    });

    private static string Aviso(IEliminable registro) => registro switch
    {
        Pago { Anulado: true } => "El pago sigue anulado: restaurarlo no lo vuelve a aplicar al saldo.",
        Cargo { Anulado: true } => "El cargo sigue anulado: restaurarlo no lo vuelve a sumar al saldo del pedido.",
        EntradaInventario { Anulada: true } => "La entrada sigue anulada: su stock no vuelve.",
        Animal { Activo: false } or Cliente { Activo: false } or Producto { Activo: false } or ClasificacionProducto { Activo: false }
            or Transporte { Activo: false } or Camara { Activa: false } => "Quedó inactivo: actívalo desde su ficha para volver a usarlo.",
        _ => ""
    };

    private async Task<(string Codigo, string Mensaje, string Valor)?> Impedimento(IEliminable registro) => registro switch
    {
        Animal a => await EnUso(db.Animales.AnyAsync(x => x.Id != a.Id && x.EliminadoEn == null && x.Identificacion == a.Identificacion), "animal", a.Identificacion),
        ControlSanitario c => await Padre(db.Animales, c.AnimalId, x => x.Identificacion, "el animal"),
        ClasificacionProducto c => await EnUso(db.ClasificacionesProducto.AnyAsync(x => x.Id != c.Id && x.EliminadoEn == null && x.Codigo == c.Codigo), "clasificación", c.Codigo),
        Producto p => await EnUso(db.Productos.AnyAsync(x => x.Id != p.Id && x.EliminadoEn == null && x.Codigo == p.Codigo), "producto", p.Codigo)
            ?? await Padre(db.ClasificacionesProducto, p.ClasificacionProductoId, x => x.Codigo, "la clasificación"),
        PrecioProducto p => await Padre(db.Productos, p.ProductoId, x => x.Codigo, "el producto"),
        Cliente c => c.IdentificacionFiscal == "" ? null
            : await EnUso(db.Clientes.AnyAsync(x => x.Id != c.Id && x.EliminadoEn == null && x.IdentificacionFiscal == c.IdentificacionFiscal), "cliente", c.IdentificacionFiscal),
        Usuario u => await EnUso(db.Usuarios.AnyAsync(x => x.Id != u.Id && x.EliminadoEn == null && (x.Login == u.Login || x.Correo == u.Correo)), "usuario", u.Login),
        Cotizacion c => await EnUso(db.Cotizaciones.AnyAsync(x => x.Id != c.Id && x.EliminadoEn == null && x.Codigo == c.Codigo), "cotización", c.Codigo)
            ?? await Padre(db.Clientes, c.ClienteId, x => x.Nombre, "el cliente"),
        Pedido p => await EnUso(db.Pedidos.AnyAsync(x => x.Id != p.Id && x.EliminadoEn == null && x.Codigo == p.Codigo), "pedido", p.Codigo)
            ?? await Padre(db.Clientes, p.ClienteId, x => x.Nombre, "el cliente"),
        Cargo c => await Padre(db.Pedidos, c.PedidoId, x => x.Codigo, "el pedido"),
        Sena s => await Padre(db.Pedidos, s.PedidoId, x => x.Codigo, "el pedido"),
        Entrega e => await Padre(db.Pedidos, e.PedidoId, x => x.Codigo, "el pedido"),
        Pago p => await Padre(db.Clientes, p.ClienteId, x => x.Nombre, "el cliente"),
        OrdenProduccion o => await EnUso(db.OrdenesProduccion.AnyAsync(x => x.Id != o.Id && x.EliminadoEn == null && x.Codigo == o.Codigo), "orden", o.Codigo),
        Lote l => await EnUso(db.Lotes.AnyAsync(x => x.Id != l.Id && x.EliminadoEn == null && x.Codigo == l.Codigo), "lote", l.Codigo)
            ?? await Padre(db.Productos, l.ProductoId, x => x.Codigo, "el producto"),
        Pesaje p => await Padre(db.Lotes, p.LoteId, x => x.Codigo, "el lote"),
        EntradaInventario e => await Padre(db.Lotes, e.LoteId, x => x.Codigo, "el lote"),
        ControlFrio c => await Padre(db.Lotes, c.LoteId, x => x.Codigo, "el lote"),
        Transporte t => await EnUso(db.Transportes.AnyAsync(x => x.Id != t.Id && x.EliminadoEn == null && x.Codigo == t.Codigo), "transporte", t.Codigo),
        Camara c => await EnUso(db.Camaras.AnyAsync(x => x.Id != c.Id && x.EliminadoEn == null && x.Codigo == c.Codigo), "cámara", c.Codigo),
        Ruta r => await EnUso(db.Rutas.AnyAsync(x => x.Id != r.Id && x.EliminadoEn == null && x.Codigo == r.Codigo), "ruta", r.Codigo),
        _ => null
    };

    private static async Task<(string, string, string)?> EnUso(Task<bool> usado, string que, string codigo) =>
        await usado ? ("CODIGO_EN_USO", $"Otro registro vigente ({que}) ya usa «{codigo}». Cámbialo o elimínalo antes de restaurar este.", codigo) : null;

    private async Task<(string, string, string)?> Padre<T>(DbSet<T> set, Guid? id, Func<T, string> codigo, string que) where T : class, IEliminable
    {
        if (id is null)
            return null;
        var padre = await set.FindAsync(id.Value);
        return padre is { EliminadoEn: not null }
            ? ("PADRE_ELIMINADO", $"{char.ToUpperInvariant(que[0])}{que[1..]} {codigo(padre)} también está en la papelera; restaura primero ese registro.", codigo(padre))
            : null;
    }

    private static Tipo Buscar(string tipo) => PorClave.GetValueOrDefault(tipo.Trim())
        ?? throw new ReglaException("TIPO_INVALIDO", $"«{tipo}» no es un tipo de la papelera.", 400, new { campo = "tipo", valor = tipo });
}
