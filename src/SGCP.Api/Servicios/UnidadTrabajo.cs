using System.Data;
using Microsoft.EntityFrameworkCore;
using SGCP.Api.Datos;
namespace SGCP.Api.Servicios;

public class UnidadTrabajo(SgcpContext db)
{
    /// <summary>Ejecuta la acción en una transacción serializable. Si ya hay una abierta (una operación compuesta, como la
    /// venta rápida, que llama a otras), la acción corre dentro de ella: guarda sus cambios y deja la confirmación a quien abrió.</summary>
    public async Task<T> Ejecutar<T>(Func<Task<T>> accion)
    {
        if (db.Database.CurrentTransaction is not null)
        {
            var parcial = await accion();
            await db.SaveChangesAsync();
            return parcial;
        }
        await using var transaccion = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        var resultado = await accion();
        await db.SaveChangesAsync();
        await transaccion.CommitAsync();
        return resultado;
    }
}
