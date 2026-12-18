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
        g.DrawString("Medio: " + r.Medio + (string.IsNullOrWhiteSpace(r.Comprobante) ? "" : " · comprobante " + r.Comprobante), normal, XBrushes.Black, x, y); y += 24;
        g.DrawString("Documento sin valor fiscal.", bold, XBrushes.Black, x, y); y += 18;
        g.DrawString("Saldo actual del cliente: Bs " + r.SaldoActualCliente.ToString("N2", Cultura), normal, XBrushes.Black, x, y);
        if (r.Tipo == "SENA" && r.PedidoCodigo is not null)
        {
            y += 18;
            g.DrawString("Anticipo del pedido " + r.PedidoCodigo, bold, XBrushes.Black, x, y);
        }
        if (r.ImporteDevuelto is not null)
        {
            // Recuadro de la devolución de la seña (campos de devolución de Sena).
            y += 16;
            var caja = new XRect(x, y, page.Width.Point - 2 * x, 62);
            g.DrawRectangle(XPens.Black, caja);
            g.DrawString("DEVOLUCIÓN DE LA SEÑA", bold, XBrushes.Black, x + 8, y + 15);
            g.DrawString($"Importe: Bs {r.ImporteDevuelto.Value.ToString("N2", Cultura)}", normal, XBrushes.Black, x + 8, y + 30);
            g.DrawString("Fecha: " + (r.FechaDevolucion is { } f ? HoraBolivia.Local(f).ToString("dd/MM/yyyy HH:mm", Cultura) : "—"), normal, XBrushes.Black, x + 150, y + 30);
            g.DrawString("Medio: " + (string.IsNullOrWhiteSpace(r.MedioDevolucion) ? "—" : r.MedioDevolucion), normal, XBrushes.Black, x + 8, y + 45);
            g.DrawString("Referencia: " + (string.IsNullOrWhiteSpace(r.ReferenciaDevolucion) ? "—" : r.ReferenciaDevolucion), normal, XBrushes.Black, x + 150, y + 45);
            y += 62;
        }
        if (r.Anulado)
        {
            // Sello en diagonal, en negro con transparencia: el documento es blanco y negro.
            var centro = new XPoint(page.Width.Point / 2, page.Height.Point / 2);
            var estado = g.Save();
            g.RotateAtTransform(-30, centro);
            g.DrawString("ANULADO", new XFont("SGCP-Reporte", 54, XFontStyleEx.Bold),
                new XSolidBrush(XColor.FromArgb(70, 0, 0, 0)), new XRect(centro.X - 200, centro.Y - 40, 400, 80), XStringFormats.Center);
            g.Restore(estado);
            y += 24;
            g.DrawString("Motivo de la anulación: " + r.MotivoAnulacion, bold, XBrushes.Black, x, y);
        }
        var firma = Math.Max(y + 60, 470);
        g.DrawLine(XPens.Black, x, firma, x + 220, firma);
        g.DrawString("Firma", normal, XBrushes.Black, x + 95, firma + 15);
        using var ms = new MemoryStream(); doc.Save(ms); return ms.ToArray();
    }
}
