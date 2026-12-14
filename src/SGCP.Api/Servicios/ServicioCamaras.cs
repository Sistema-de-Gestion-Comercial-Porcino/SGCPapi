using Microsoft.EntityFrameworkCore;
using SGCP.Api.Comun;
using SGCP.Api.Contratos.Peticiones;
using SGCP.Api.Datos;
using SGCP.Api.Dominio.Entidades;
using SGCP.Api.Dominio.Enumeraciones;

namespace SGCP.Api.Servicios;

/// <summary>
/// Cámaras y lugares de almacén (S-E). Cada error dice qué cámara, qué está mal y qué hacer, con el campo en
/// <c>detalles</c> para que la web lo muestre junto al control correspondiente.
/// </summary>
public class ServicioCamaras(SgcpContext db, UnidadTrabajo unidad, ServicioAuditoria auditoria)
{
    public Task<Guid> Crear(CamaraPeticion p) => unidad.Ejecutar(async () =>
    {
        var camara = new Camara { Activa = true };
        await Aplicar(camara, p);
        db.Camaras.Add(camara);
        auditoria.Registrar("CREAR_CAMARA", "Camara", camara.Id);
        return camara.Id;
    });

    private async Task Aplicar(Camara camara, CamaraPeticion p)
    {
        var codigo = p.Codigo.Trim().ToUpperInvariant();
        var nombre = p.Nombre.Trim();
        if (await db.Camaras.AnyAsync(x => x.Codigo == codigo && x.Id != camara.Id))
            throw new ReglaException("CAMARA_CODIGO_REPETIDO",
                $"Ya existe una cámara con el código {codigo}. Usa otro código o edita esa cámara.", 409,
                new { campo = "codigo", valor = codigo, motivo = "Repetido" });
        if (p.CapacidadKg <= 0 || p.CapacidadKg > 9999999m || decimal.Round(p.CapacidadKg, 3) != p.CapacidadKg)
            throw new ReglaException("CAMARA_CAPACIDAD_INVALIDA",
                $"La capacidad de «{nombre}» debe ser mayor que 0 kg, con hasta tres decimales.", 400,
                new { campo = "capacidadKg", valor = p.CapacidadKg, motivo = "Debe ser mayor que cero" });
        decimal? minima = null, maxima = null;
        if (p.Tipo != TipoCamara.AMBIENTE)
        {
            if (p.TemperaturaMinima is null || p.TemperaturaMaxima is null)
                throw new ReglaException("CAMARA_RANGO_REQUERIDO",
                    $"«{nombre}» es de {p.Tipo.ToString().ToLowerInvariant()}: indica la temperatura mínima y la máxima en °C.", 400,
                    new { campo = p.TemperaturaMinima is null ? "temperaturaMinima" : "temperaturaMaxima", valor = (object?)null, motivo = "Obligatoria" });
            if (p.TemperaturaMinima < -100 || p.TemperaturaMaxima > 100)
                throw new ReglaException("CAMARA_RANGO_INVALIDO",
                    $"El rango de «{nombre}» debe estar entre -100 y 100 °C.", 400,
                    new { campo = p.TemperaturaMinima < -100 ? "temperaturaMinima" : "temperaturaMaxima", valor = p.TemperaturaMinima < -100 ? p.TemperaturaMinima : p.TemperaturaMaxima, motivo = "Fuera de -100 a 100" });
            if (p.TemperaturaMinima >= p.TemperaturaMaxima)
                throw new ReglaException("CAMARA_RANGO_INVALIDO",
                    $"En «{nombre}» la mínima ({p.TemperaturaMinima:0.##} °C) debe ser menor que la máxima ({p.TemperaturaMaxima:0.##} °C).", 400,
                    new { campo = "temperaturaMinima", valor = p.TemperaturaMinima, motivo = "Mayor o igual a la máxima" });
            minima = decimal.Round(p.TemperaturaMinima.Value, 2);
            maxima = decimal.Round(p.TemperaturaMaxima.Value, 2);
        }
        camara.Codigo = codigo;
        camara.Nombre = nombre;
        camara.Tipo = p.Tipo;
        camara.CapacidadKg = p.CapacidadKg;
        camara.TemperaturaMinima = minima;
        camara.TemperaturaMaxima = maxima;
    }
}
