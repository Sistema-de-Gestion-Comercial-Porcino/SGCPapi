using Microsoft.EntityFrameworkCore;
using SGCP.Api.Comun;
using SGCP.Api.Contratos.Respuestas;
using SGCP.Api.Datos;
using SGCP.Api.Dominio.Enumeraciones;

namespace SGCP.Api.Servicios;

/// <summary>Contrato de integración con S-E: las capacidades y rangos pertenecen a la gestión de cámaras.</summary>
public interface IAlertasCamarasTablero
{
    Task<(bool Disponible, IReadOnlyList<AlertaTablero> Alertas)> Consultar(CancellationToken cancelacion);
}

/// <summary>Lectura del inventario físico y del último control vigente de cada cámara; no modifica stock ni evaluaciones.</summary>
public class AlertasCamarasTablero(SgcpContext db) : IAlertasCamarasTablero
{
    public async Task<(bool Disponible, IReadOnlyList<AlertaTablero> Alertas)> Consultar(CancellationToken cancelacion)
    {
        var camaras = await db.Camaras.AsNoTracking().Vigentes().OrderBy(x => x.Codigo).ToListAsync(cancelacion);
        if (camaras.Count == 0) return (true, []);
        var ids = camaras.Select(x => x.Id).ToArray();
        var existencias = await (from e in db.Existencias.AsNoTracking()
            join l in db.Lotes.AsNoTracking() on e.LoteId equals l.Id
            where e.CamaraId != null && ids.Contains(e.CamaraId.Value) && e.CantidadFisica > 0
            select new { CamaraId = e.CamaraId!.Value, e.CantidadFisica, l.Unidad }).ToListAsync(cancelacion);
        // El mismo cálculo que usa la gestión de cámaras: todo stock físico ocupa espacio,
        // incluso bloqueado o reservado. Las unidades se muestran aparte de los kg.
        var kg = existencias.GroupBy(x => x.CamaraId)
            .ToDictionary(g => g.Key, g => g.Sum(x => ServicioCamaras.EnKg(x.CantidadFisica, x.Unidad)));
        var unidades = existencias.Where(x => x.Unidad == "unidad").GroupBy(x => x.CamaraId)
            .ToDictionary(g => g.Key, g => g.Sum(x => x.CantidadFisica));
        var controles = await db.ControlesFrio.AsNoTracking().Vigentes()
            .Where(x => x.CamaraId != null && ids.Contains(x.CamaraId.Value))
            .Select(x => new { CamaraId = x.CamaraId!.Value, x.Id, x.Fecha, x.Temperatura }).ToListAsync(cancelacion);
        var ultimos = controles.OrderByDescending(x => x.Fecha).ThenBy(x => x.Id)
            .GroupBy(x => x.CamaraId).ToDictionary(g => g.Key, g => g.First());
        List<AlertaTablero> alertas = [];
        foreach (var camara in camaras)
        {
            var ruta = "/Camaras/Detalle/" + camara.Id;
            var ocupado = kg.GetValueOrDefault(camara.Id);
            // Comparar antes de redondear: 89,999 % no debe disparar el aviso del 90 %.
            if (camara.CapacidadKg > 0 && ocupado * 100m >= camara.CapacidadKg * 90m)
                alertas.Add(new("CAMARA_OCUPACION_ALTA", "media", $"{camara.Nombre}: ocupación alta",
                    $"{ocupado:N3} de {camara.CapacidadKg:N3} kg ({ocupado * 100m / camara.CapacidadKg:N1} %) · {unidades.GetValueOrDefault(camara.Id):0.###} unidades aparte", ruta));
            if (camara.Tipo != TipoCamara.AMBIENTE && camara.TemperaturaMinima is { } minima && camara.TemperaturaMaxima is { } maxima
                && ultimos.TryGetValue(camara.Id, out var ultima) && (ultima.Temperatura < minima || ultima.Temperatura > maxima))
                alertas.Add(new("CAMARA_FUERA_DE_RANGO", "alta", $"{camara.Nombre}: temperatura fuera de rango",
                    $"Última lectura: {ultima.Temperatura:N2} °C · rango {minima:N2} a {maxima:N2} °C · {HoraBolivia.Dia(ultima.Fecha):dd/MM/yyyy} {ultima.Fecha.AddHours(-4):HH:mm} (Bolivia)", ruta));
        }
        return (true, alertas);
    }
}
