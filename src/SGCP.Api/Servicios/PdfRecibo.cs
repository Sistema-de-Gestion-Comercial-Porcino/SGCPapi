using System.Globalization;
using PdfSharp.Drawing;
using PdfSharp.Fonts;
using PdfSharp.Pdf;
using SGCP.Api.Comun;
using SGCP.Api.Contratos.Respuestas;

namespace SGCP.Api.Servicios;

internal static class PdfRecibo
{
    private static readonly CultureInfo Cultura = CultureInfo.GetCultureInfo("es-BO");
    static PdfRecibo() { if (GlobalFontSettings.FontResolver is null) GlobalFontSettings.FontResolver = new FuenteReportes(); }

    public static byte[] Crear(ReciboRespuesta r)
    {
        using var doc = new PdfDocument();
        var page = doc.AddPage(); page.Size = PdfSharp.PageSize.A5;
        using var g = XGraphics.FromPdfPage(page);
        var titulo = r.Tipo == "SENA" ? "RECIBO DE SEÑA" : "RECIBO DE PAGO";
        var normal = new XFont("SGCP-Reporte", 9);
        var bold = new XFont("SGCP-Reporte", 10, XFontStyleEx.Bold);
        var title = new XFont("SGCP-Reporte", 16, XFontStyleEx.Bold);
        double x = 42, y = 48;
        g.DrawString(titulo + " N.º " + r.Referencia, title, XBrushes.Black, x, y);
        y += 36;
        g.DrawString("Recibí de: " + r.NombreCliente, bold, XBrushes.Black, x, y); y += 24;
        g.DrawString($"La suma de: Bs {r.Importe.ToString("N2", Cultura)} ({r.ImporteEnLetras})", normal, XBrushes.Black, x, y); y += 24;
        g.DrawString("Por concepto de:", bold, XBrushes.Black, x, y); y += 18;
        foreach (var a in r.Aplicaciones)
        {
            g.DrawString($"{a.Pedido} · {a.Concepto}: Bs {a.Importe.ToString("N2", Cultura)}", normal, XBrushes.Black, x + 12, y);
            y += 18;
        }
        g.DrawString("Medio: " + r.Medio, normal, XBrushes.Black, x, y); y += 24;
        g.DrawString("Documento sin valor fiscal.", bold, XBrushes.Black, x, y); y += 18;
        g.DrawString("Saldo actual del cliente: Bs " + r.SaldoActualCliente.ToString("N2", Cultura), normal, XBrushes.Black, x, y);
        if (r.Tipo == "SENA" && r.PedidoId is not null)
            g.DrawString("Anticipo del pedido: " + r.Aplicaciones.FirstOrDefault()?.Pedido, normal, XBrushes.Black, x, y + 18);
        if (r.ImporteDevuelto is not null)
        {
            y += 42;
            g.DrawString($"Devolución: Bs {r.ImporteDevuelto.Value.ToString("N2", Cultura)} · {r.FechaDevolucion?.ToString("dd/MM/yyyy", Cultura)} · {r.MedioDevolucion} · {r.ReferenciaDevolucion}", normal, XBrushes.Black, x, y);
        }
        if (r.Anulado)
        {
            g.DrawString("ANULADO", new XFont("SGCP-Reporte", 34, XFontStyleEx.Bold),
                new XSolidBrush(XColor.FromArgb(130, 170, 0, 0)), 110, 260);
            g.DrawString("Motivo: " + r.MotivoAnulacion, normal, XBrushes.Black, x, 280);
        }
        g.DrawLine(XPens.Black, x, 350, x + 220, 350);
        g.DrawString("Firma", normal, XBrushes.Black, x + 95, 365);
        using var ms = new MemoryStream(); doc.Save(ms); return ms.ToArray();
    }
}
