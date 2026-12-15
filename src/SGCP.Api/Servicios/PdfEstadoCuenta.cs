using System.Text.Json;
using System.Globalization;
using PdfSharp.Drawing;
using PdfSharp.Fonts;
using PdfSharp.Pdf;

namespace SGCP.Api.Servicios;

internal static class PdfEstadoCuenta
{
    private static readonly CultureInfo Cultura = CultureInfo.GetCultureInfo("es-BO");

    static PdfEstadoCuenta()
    {
        if (GlobalFontSettings.FontResolver is null)
            GlobalFontSettings.FontResolver = new FuenteReportes();
    }

    public static byte[] Crear(object datos)
    {
        using var doc = new PdfDocument();
        var page = doc.AddPage();

        using var g = XGraphics.FromPdfPage(page);

        var bold = new XFont("SGCP-Reporte", 10, XFontStyleEx.Bold);
        var normal = new XFont("SGCP-Reporte", 9);

        g.DrawString("Estado de cuenta", bold, XBrushes.Black, 42, 48);
        g.DrawString("Documento sin valor fiscal.", bold, XBrushes.Black, 42, 72);

        var rect = new XRect(
            42,
            96,
            page.Width.Point - 84,
            page.Height.Point - 140
        );

        g.DrawString(
            JsonSerializer.Serialize(datos),
            normal,
            XBrushes.Black,
            rect,
            XStringFormats.TopLeft
        );

        using var ms = new MemoryStream();
        doc.Save(ms);

        return ms.ToArray();
    }
}
