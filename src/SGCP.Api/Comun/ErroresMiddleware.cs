using Microsoft.EntityFrameworkCore;
using MySql.Data.MySqlClient;
using SGCP.Api.Contratos.Respuestas;
namespace SGCP.Api.Comun;

public class ErroresMiddleware(RequestDelegate siguiente, ILogger<ErroresMiddleware> log)
{
    public async Task InvokeAsync(HttpContext contexto)
    {
        try
        { await siguiente(contexto); }
        catch (ReglaException e)
        {
            contexto.Response.StatusCode = e.Estado;
            await contexto.Response.WriteAsJsonAsync(new ErrorRespuesta(e.Codigo,
                e.Message,
                e.Detalles));
        }
        catch (Exception e) when (EsInterbloqueo(e))
        {
            contexto.Response.StatusCode = 409;
            await contexto.Response.WriteAsJsonAsync(new ErrorRespuesta("CONFLICTO_CONCURRENTE",
                "Otra operación actualizó los mismos datos. Actualiza y vuelve a intentar.",
                []));
        }
        catch (DbUpdateException e) when (CampoDuplicado(e) is { } campo)
        {
            // M-04: decir qué dato está repetido en lugar del mensaje genérico.
            log.LogInformation("Registro duplicado: {Campo}", campo);
            contexto.Response.StatusCode = 409;
            var propiedad = PropiedadDuplicada(e);
            var entrada = e.Entries.FirstOrDefault(x => x.Metadata.FindProperty(propiedad) is not null);
            var valor = entrada is null ? null : DetalleError.ValorSeguro(propiedad, entrada.Property(propiedad).CurrentValue);
            var mensaje = "Ya existe un registro con " + campo + (string.IsNullOrWhiteSpace(valor) ? "" : $" (“{valor}”)") + ". Usa otro valor.";
            await contexto.Response.WriteAsJsonAsync(new ErrorRespuesta("REGISTRO_DUPLICADO",
                mensaje,
                [new DetalleError(propiedad, valor, mensaje)]));
        }
        catch (DbUpdateException e)
        {
            log.LogWarning(e, "Conflicto al persistir una operación");
            contexto.Response.StatusCode = 409;
            await contexto.Response.WriteAsJsonAsync(new ErrorRespuesta("CONFLICTO_DATOS",
                "Los datos cambiaron o existe un registro con el mismo identificador. Actualiza y vuelve a intentar.",
                [new DetalleError("", null, "Actualiza el formulario para recuperar la versión vigente y vuelve a guardar.")]));
        }
        catch (Exception e)
        {
            log.LogError(e, "Error de operación");
            contexto.Response.StatusCode = 500;
            await contexto.Response.WriteAsJsonAsync(new ErrorRespuesta("ERROR_INTERNO",
                "No se pudo completar la operación.",
                []));
        }
    }

    private static readonly Dictionary<string, string> Campos = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Animales.Identificacion"] = "ese arete (identificación del animal)",
        ["Lotes.Codigo"] = "ese código de lote",
        ["Pagos.ReferenciaUnica"] = "esa referencia de pago o seña",
        ["InsumosProduccion.ReferenciaUnica"] = "esa referencia de consumo",
        ["ComprobantesFiscales.ReferenciaUnica"] = "esa referencia fiscal",
        ["Clientes.IdentificacionFiscalUnica"] = "ese documento (CI/NIT)",
        ["Productos.Codigo"] = "ese código de producto",
        ["ClasificacionesProducto.Codigo"] = "ese código de clasificación",
        ["Transportes.Codigo"] = "ese código de transporte",
        ["Rutas.Codigo"] = "ese código de ruta",
        ["Usuarios.Login"] = "ese usuario (login)",
        ["Usuarios.Correo"] = "ese correo"
    };

    private static string PropiedadDuplicada(Exception? e)
    {
        for (; e is not null; e = e.InnerException)
        {
            var m = System.Text.RegularExpressions.Regex.Match(e.Message, @"UNIQUE constraint failed: \w+\.(\w+)|IX_\w+?_(\w+)'");
            if (m.Success)
            {
                var campo = m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value;
                return campo == "IdentificacionFiscalUnica" ? "IdentificacionFiscal" : campo;
            }
        }
        return "";
    }

    /// <summary>M-04 · Tabla.Columna del índice único violado, en los tres motores: MySQL («for key 'Tabla.IX_Tabla_Col'»),
    /// SQL Server («unique index 'IX_Tabla_Col'» con «object 'dbo.Tabla'») y SQLite («UNIQUE constraint failed: Tabla.Col»).
    /// Devuelve el nombre legible del campo, o null si no es un duplicado conocido.</summary>
    public static string? CampoDuplicado(Exception? e)
    {
        for (; e is not null; e = e.InnerException)
        {
            var m = System.Text.RegularExpressions.Regex.Match(e.Message, @"UNIQUE constraint failed: (\w+\.\w+)");
            if (!m.Success)
                m = System.Text.RegularExpressions.Regex.Match(e.Message, @"IX_(\w+?)_(\w+)'");
            if (!m.Success)
                continue;
            var clave = m.Groups.Count > 2 && m.Groups[2].Success ? m.Groups[1].Value + "." + m.Groups[2].Value : m.Groups[1].Value;
            if (Campos.TryGetValue(clave, out var campo))
                return campo;
        }
        return null;
    }

    /// <summary>
    /// Interbloqueo o espera de bloqueo agotada, en cualquier nivel de la cadena de excepciones.
    /// SQL Server lo entrega envuelto (InvalidOperationException → DbUpdateException → SqlException); MySQL, directo.
    /// MySQL: 1213 interbloqueo, 1205 espera agotada. SQL Server: 1205 interbloqueo, 1222 espera agotada.
    /// </summary>
    private static bool EsInterbloqueo(Exception? e)
    {
        for (; e is not null; e = e.InnerException)
            if (e is MySqlException { Number: 1213 or 1205 } || e is Microsoft.Data.SqlClient.SqlException { Number: 1205 or 1222 })
                return true;
        return false;
    }
}
