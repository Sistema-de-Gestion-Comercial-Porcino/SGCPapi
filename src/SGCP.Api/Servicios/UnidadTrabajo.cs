using System.Data;
using Microsoft.EntityFrameworkCore;
using SGCP.Api.Comun;
using SGCP.Api.Datos;
namespace SGCP.Api.Servicios;

public class UnidadTrabajo(SgcpContext db)
{
    private const int Intentos = 6;

    /// <summary>Ejecuta la acción en una transacción serializable. Si ya hay una abierta (una operación compuesta, como la
    /// venta directa, que llama a otras), la acción corre dentro de ella: guarda sus cambios y deja la confirmación a quien abrió.
    /// Si la base la cancela porque otra persona tocaba los mismos datos al mismo tiempo (interbloqueo), la repite sola hasta
    /// cinco veces más en lugar de pedirle al usuario que vuelva a intentar. La espera crece y es al azar, para que las
    /// operaciones que chocaron no vuelvan a chocar al mismo tiempo (entre todas, a lo sumo unos 2,5 s).</summary>
    public async Task<T> Ejecutar<T>(Func<Task<T>> accion)
    {
        if (db.Database.CurrentTransaction is not null)
        {
            var parcial = await accion();
            await db.SaveChangesAsync();
            return parcial;
        }
        // Solo se repite si la operación empezó sin cambios pendientes: al repetir se descarta lo que hizo el intento fallido.
        var repetible = !db.ChangeTracker.HasChanges();
        for (var intento = 1; ; intento++)
        {
            try
            {
                await using var transaccion = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
                var resultado = await accion();
                await db.SaveChangesAsync();
                await transaccion.CommitAsync();
                return resultado;
            }
            catch (Exception e) when (repetible && intento < Intentos && ErroresBaseDatos.EsInterbloqueo(e))
            {
                db.ChangeTracker.Clear();
                await Task.Delay(Random.Shared.Next(10, 40 << intento));
            }
        }
    }
}
