using MySql.Data.MySqlClient;
namespace SGCP.Api.Comun;

public static class ErroresBaseDatos
{
    /// <summary>La base canceló la transacción porque otra usaba los mismos datos (interbloqueo o espera agotada).</summary>
    public static bool EsInterbloqueo(Exception? e)
    {
        for (; e is not null; e = e.InnerException)
            if (e is MySqlException { Number: 1213 or 1205 } || e is Microsoft.Data.SqlClient.SqlException { Number: 1205 or 1222 })
                return true;
        return false;
    }
}
