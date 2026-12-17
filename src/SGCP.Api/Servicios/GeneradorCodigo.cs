using Microsoft.EntityFrameworkCore;
using SGCP.Api.Datos;
namespace SGCP.Api.Servicios;

/// <summary>Números correlativos que pone el sistema: COT-001, PED-001, OP-001, RUT-001, REC-001 (pagos y señas) y LOT-001
/// (lotes). Nadie los escribe a mano.</summary>
public class GeneradorCodigo(SgcpContext db)
{
    public async Task<string> SiguienteAsync(string prefijo)
    {
        var (guardados, enEstaOperacion) = prefijo switch
        {
            "COT" => (db.Cotizaciones.Select(x => x.Codigo), db.Cotizaciones.Local.Select(x => x.Codigo)),
            "PED" => (db.Pedidos.Select(x => x.Codigo), db.Pedidos.Local.Select(x => x.Codigo)),
            "OP" => (db.OrdenesProduccion.Select(x => x.Codigo), db.OrdenesProduccion.Local.Select(x => x.Codigo)),
            "RUT" => (db.Rutas.Select(x => x.Codigo), db.Rutas.Local.Select(x => x.Codigo)),
            "REC" => (db.Pagos.Select(x => x.ReferenciaUnica), db.Pagos.Local.Select(x => x.ReferenciaUnica)),
            "LOT" => (db.Lotes.Select(x => x.Codigo), db.Lotes.Local.Select(x => x.Codigo)),
            _ => throw new ArgumentException("Prefijo no implementado.", nameof(prefijo))
        };
        var inicio = prefijo + "-";
        // Antes se traían todos los códigos de la tabla para buscar el mayor; ahora solo los más largos con ese prefijo
        // (PED-1000 es más largo que PED-999), que la base encuentra por su índice.
        var ultimos = await guardados.Where(x => x.StartsWith(inicio))
            .OrderByDescending(x => x.Length).ThenByDescending(x => x).Take(50).ToListAsync();
        var numeros = ultimos.Concat(enEstaOperacion.Where(x => x.StartsWith(inicio))).Select(Numero).Where(x => x > 0).ToList();
        if (numeros.Count == 0 && ultimos.Count == 50)
            // Solo si hay códigos con ese prefijo que no terminan en número (escritos a mano antes): se revisan todos.
            numeros = (await guardados.Where(x => x.StartsWith(inicio)).ToListAsync()).Select(Numero).ToList();
        return $"{prefijo}-{numeros.DefaultIfEmpty(0).Max() + 1:D3}";
    }

    private static int Numero(string codigo) => int.TryParse(codigo.Split('-').Last(), out var n) ? n : 0;
}
