using QRCoder;
namespace SGCP.Api.Comun;

/// <summary>Sprint 6 · Código QR (por ejemplo, el enlace de seguimiento del pedido en la nota de venta). Devuelve la matriz de
/// módulos, sin margen, para dibujarla como cuadros vectoriales: se imprime nítida a cualquier tamaño.</summary>
public static class CodigoQr
{
    public static bool[,] Matriz(string texto)
    {
        using var generador = new QRCodeGenerator();
        // Corrección M (15 %): tolera una nota algo arrugada o manchada sin que el código crezca demasiado.
        using var datos = generador.CreateQrCode(texto, QRCodeGenerator.ECCLevel.M);
        var filas = datos.ModuleMatrix;
        // QRCoder agrega 4 módulos de margen por lado; el margen lo pone quien dibuja.
        const int margen = 4;
        var lado = filas.Count - 2 * margen;
        var m = new bool[lado, lado];
        for (var y = 0; y < lado; y++)
            for (var x = 0; x < lado; x++)
                m[y, x] = filas[y + margen][x + margen];
        return m;
    }
}
