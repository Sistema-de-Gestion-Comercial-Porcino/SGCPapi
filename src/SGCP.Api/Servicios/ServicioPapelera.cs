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
/// </summary>
public class ServicioPapelera(SgcpContext db)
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
            EliminadoEn = x.EliminadoEn!.Value, EliminadoPorId = x.EliminadoPorId, Motivo = x.MotivoEliminacion })),
        new("Usuario", "Usuario", db => Eliminados(db.Usuarios).Select(x => new Fila { Id = x.Id, Codigo = x.Login, Detalle = x.Nombre,
            EliminadoEn = x.EliminadoEn!.Value, EliminadoPorId = x.EliminadoPorId, Motivo = x.MotivoEliminacion })),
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
                f.Fila.EliminadoPorId is Guid u && nombres.TryGetValue(u, out var n) ? n : "", f.Fila.Motivo))
            .Where(e => string.IsNullOrEmpty(texto)
                || e.Codigo.Contains(texto, StringComparison.OrdinalIgnoreCase)
                || e.Descripcion.Contains(texto, StringComparison.OrdinalIgnoreCase)
                || e.Motivo.Contains(texto, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(e => e.EliminadoEn).ThenBy(e => e.Id)
            .ToList();
        return new([.. elementos.Skip((pagina - 1) * tamano).Take(tamano)], pagina, tamano, elementos.Count,
            (int)Math.Ceiling((double)elementos.Count / tamano));
    }

    private static Tipo Buscar(string tipo) => PorClave.GetValueOrDefault(tipo.Trim())
        ?? throw new ReglaException("TIPO_INVALIDO", $"«{tipo}» no es un tipo de la papelera.", 400, new { campo = "tipo", valor = tipo });
}
