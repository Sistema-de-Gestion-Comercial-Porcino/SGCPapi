using Microsoft.EntityFrameworkCore;
using SGCP.Api.Comun;
using SGCP.Api.Contratos.Peticiones;
using SGCP.Api.Contratos.Respuestas;
using SGCP.Api.Datos;
using SGCP.Api.Dominio.Entidades;
using SGCP.Api.Dominio.Enumeraciones;

namespace SGCP.Api.Servicios;

/// <summary>
/// Cámaras y lugares de almacén (S-E). Cada error dice qué cámara, qué está mal y qué hacer, con el campo en
/// <c>detalles</c> para que la web lo muestre junto al control correspondiente.
/// </summary>
public class ServicioCamaras(SgcpContext db, UnidadTrabajo unidad, ServicioAuditoria auditoria, ServicioEliminacion eliminacion)
{
    public Task<Guid> Crear(CamaraPeticion p) => unidad.Ejecutar(async () =>
    {
        var camara = new Camara { Activa = true };
        await Aplicar(camara, p);
        db.Camaras.Add(camara);
        auditoria.Registrar("CREAR_CAMARA", "Camara", camara.Id);
        return camara.Id;
    });

    public Task<Guid> Editar(Guid id, CamaraPeticion p) => unidad.Ejecutar(async () =>
    {
        var camara = await Buscar(id);
        Validar.NoEliminado(camara, $"La cámara {camara.Nombre}", "id");
        var ocupado = await KgOcupados(id);
        if (p.CapacidadKg < ocupado)
            throw new ReglaException("CAMARA_CAPACIDAD_MENOR_A_OCUPADO",
                $"«{camara.Nombre}» tiene {Kg(ocupado)} kg; la capacidad no puede ser {Kg(p.CapacidadKg)} kg. Indica al menos {Kg(ocupado)} kg o retira lotes antes.", 409,
                new { campo = "capacidadKg", valor = p.CapacidadKg, motivo = $"Ocupado {Kg(ocupado)} kg" });
        await Aplicar(camara, p);
        auditoria.Registrar("EDITAR_CAMARA", "Camara", camara.Id);
        return camara.Id;
    });

    public Task<bool> CambiarEstado(Guid id, bool activa) => unidad.Ejecutar(async () =>
    {
        var camara = await Buscar(id);
        if (activa)
            Validar.NoEliminado(camara, $"La cámara {camara.Nombre}", "id");
        else
            await ExigirVacia(camara, "desactivar");
        camara.Activa = activa;
        auditoria.Registrar("ESTADO_CAMARA", "Camara", id);
        return true;
    });

    /// <summary>
    /// Cámara: se borra de la base si nunca tuvo existencias ni controles de frío; con historial va a la papelera e
    /// inactiva. Con stock se rechaza (CAMARA_CON_STOCK).
    /// </summary>
    public Task<EliminacionRespuesta> Eliminar(Guid id, string? motivo) => unidad.Ejecutar(async () =>
    {
        var camara = await Buscar(id);
        await ExigirVacia(camara, "eliminar");
        var vinculos = ServicioEliminacion.Vinculos(
            (await db.Existencias.AnyAsync(x => x.CamaraId == id), "existencias"),
            (await db.ControlesFrio.AnyAsync(x => x.CamaraId == id), "controles de frío"));
        camara.Activa = false;
        return eliminacion.Eliminar(camara, "Camara", id, motivo, vinculos);
    });

    /// <summary>CAMARA_CON_STOCK si la cámara todavía guarda lotes con cantidad: dice los kg, las unidades y cuántos lotes.</summary>
    private async Task ExigirVacia(Camara camara, string accion)
    {
        var filas = await (from e in db.Existencias
                           join l in db.Lotes on e.LoteId equals l.Id
                           where e.CamaraId == camara.Id && e.CantidadFisica > 0
                           select new { e.CantidadFisica, l.Unidad }).ToListAsync();
        if (filas.Count == 0)
            return;
        var kg = filas.Sum(x => EnKg(x.CantidadFisica, x.Unidad));
        var unidades = filas.Where(x => x.Unidad == "unidad").Sum(x => x.CantidadFisica);
        var detalle = Kg(kg) + " kg" + (unidades > 0 ? $" y {unidades:0} unidades" : "");
        throw new ReglaException("CAMARA_CON_STOCK",
            $"No se puede {accion} «{camara.Nombre}»: todavía guarda {detalle} en {filas.Count} lote(s). Mueve o consume ese stock primero.", 409,
            new { campo = "id", valor = camara.Codigo, motivo = $"Con stock: {detalle}" });
    }

    public async Task<Camara> Buscar(Guid id) => await db.Camaras.FindAsync(id)
        ?? throw new ReglaException("CAMARA_NO_ENCONTRADA", "La cámara no existe. Actualiza la lista y elige otra.", 404,
            new { campo = "camaraId", valor = id, motivo = "No existe" });

    /// <summary>Kg ocupados por los lotes en kg o en g que siguen en la cámara (los gramos se dividen entre 1000).
    /// Los lotes por unidad no ocupan kg.</summary>
    public async Task<decimal> KgOcupados(Guid camaraId)
    {
        var filas = await (from e in db.Existencias
                           join l in db.Lotes on e.LoteId equals l.Id
                           where e.CamaraId == camaraId && e.CantidadFisica > 0
                           select new { e.CantidadFisica, l.Unidad }).ToListAsync();
        return filas.Sum(x => EnKg(x.CantidadFisica, x.Unidad));
    }

    /// <summary>Cantidad expresada en kg; 0 para «unidad».</summary>
    public static decimal EnKg(decimal cantidad, string unidad) => unidad switch
    {
        "kg" => cantidad,
        "g" => cantidad / 1000m,
        _ => 0m
    };

    /// <summary>Kg con separador de miles y hasta tres decimales, como se muestran en la web (1.150,5).</summary>
    public static string Kg(decimal valor) => valor.ToString("#,##0.###", System.Globalization.CultureInfo.GetCultureInfo("es-BO"));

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
