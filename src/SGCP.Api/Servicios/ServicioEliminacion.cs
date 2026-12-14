using SGCP.Api.Comun;
using SGCP.Api.Contratos.Respuestas;
using SGCP.Api.Datos;
using SGCP.Api.Dominio;
using SGCP.Api.Seguridad;
namespace SGCP.Api.Servicios;

/// <summary>
/// Regla común de la eliminación. Cada servicio decide primero si el registro se puede eliminar (sus reglas de negocio)
/// y arma la lista de vínculos: lo que lo referencia y obliga a conservarlo. Sin vínculos, el registro se borra de la
/// base junto con sus hijos propios (las claves foráneas son Restrict, así que hay que borrarlos explícitamente).
/// Con vínculos, se marca como eliminado y pasa a la papelera. Las dos formas quedan en la auditoría con el motivo.
/// </summary>
public class ServicioEliminacion(SgcpContext db, ActorActual actor, ServicioAuditoria auditoria)
{
    /// <summary>Valida el motivo con la regla de siempre (no vacío, hasta 1000 caracteres) y lo devuelve sin espacios sobrantes.</summary>
    public static string Motivo(string? motivo)
    {
        Validar.Motivo(motivo);
        return motivo!.Trim();
    }

    /// <summary>Arma la lista de vínculos a partir de pares (¿lo tiene?, nombre en plural), por ejemplo (true, "pedidos").</summary>
    public static string[] Vinculos(params (bool Tiene, string Nombre)[] candidatos) =>
        [.. candidatos.Where(c => c.Tiene).Select(c => c.Nombre).Distinct()];

    /// <param name="registro">El registro a eliminar, ya cargado y con sus reglas de negocio comprobadas.</param>
    /// <param name="entidad">Nombre del módulo en la auditoría, por ejemplo «Producto».</param>
    /// <param name="id">Identificador del registro.</param>
    /// <param name="motivo">Motivo que escribió la persona.</param>
    /// <param name="vinculos">Lo que lo referencia; vacío si se puede borrar de la base.</param>
    /// <param name="hijos">Registros que le pertenecen y se borran con él en el borrado físico.</param>
    public EliminacionRespuesta Eliminar<T>(T registro, string entidad, Guid id, string? motivo,
        IReadOnlyCollection<string> vinculos, IEnumerable<object>? hijos = null) where T : class, IEliminable
    {
        var texto = Motivo(motivo);
        if (registro.EliminadoEn is not null)
            throw new ReglaException("REGISTRO_ELIMINADO", $"Este registro de {entidad} ya está en la papelera. Restáuralo desde ahí si lo necesitas.", 409);
        if (vinculos.Count == 0)
        {
            foreach (var hijo in hijos ?? [])
                db.Remove(hijo);
            db.Remove(registro);
            auditoria.Registrar(Operacion("ELIMINAR_FISICO", texto), entidad, id);
            return new("FISICO", []);
        }
        registro.EliminadoEn = DateTime.UtcNow;
        registro.EliminadoPorId = actor.Id;
        registro.MotivoEliminacion = texto;
        auditoria.Registrar(Operacion($"ELIMINAR_LOGICO ({string.Join(", ", vinculos)})", texto), entidad, id);
        return new("LOGICO", [.. vinculos]);
    }

    // La columna Operacion admite 1200 caracteres; el motivo llega con hasta 1000.
    private static string Operacion(string accion, string motivo)
    {
        var texto = $"{accion}: {motivo}";
        return texto.Length <= 1200 ? texto : texto[..1200];
    }
}
