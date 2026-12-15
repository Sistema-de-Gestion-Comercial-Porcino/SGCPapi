using System.Globalization;
using PdfSharp.Drawing;
using PdfSharp.Fonts;
using PdfSharp.Pdf;
using SGCP.Api.Comun;
using SGCP.Api.Dominio.Entidades;

namespace SGCP.Api.Servicios;

/// <summary>Documento comercial sin valor fiscal. No representa ni sustituye una factura.</summary>
internal static class PdfNotaVenta
{
    private static readonly CultureInfo Cultura = CultureInfo.GetCultureInfo("es-BO");
    static PdfNotaVenta() { if (GlobalFontSettings.FontResolver is null) GlobalFontSettings.FontResolver = new FuenteReportes(); }

    public static byte[] Crear(NotaVenta nota, string pedido, DateTime? entregado, decimal pagado, decimal saldo)
    {
        using var doc = new PdfDocument();
        doc.Info.Title = "Nota de venta " + nota.Codigo;
        doc.Info.Author = "SGCP";
        var page = doc.AddPage(); page.Size = PdfSharp.PageSize.A4;
        using var g = XGraphics.FromPdfPage(page);
        var normal = new XFont("SGCP-Reporte", 9);
        var small = new XFont("SGCP-Reporte", 8);
        var bold = new XFont("SGCP-Reporte", 9, XFontStyleEx.Bold);
        var title = new XFont("SGCP-Reporte", 17, XFontStyleEx.Bold);
        var black = XBrushes.Black;
        double left = 42, right = page.Width.Point - 42, y = 48;
        void T(string s, XFont f, double x, double yy) => g.DrawString(s, f, black, x, yy);
        T("SGCP - Gestión comercial porcino", bold, left, y);
        T("NOTA DE VENTA", title, right - 145, y + 30);
        T("N.º " + nota.Codigo, bold, right - 145, y + 48);
        T(nota.Fecha.AddHours(-4).ToString("dd/MM/yyyy HH:mm", Cultura) + " (hora de Bolivia)", small, right - 145, y + 63);
        y += 88;
        g.DrawLine(XPens.Black, left, y, right, y);
        T("Documento sin valor fiscal. No reemplaza a la factura.", bold, left + 100, y + 18);
        y += 38;
        T("Señor(es):", bold, left, y); T(nota.NombreCliente, normal, left + 70, y);
        T("NIT/CI:", bold, left + 285, y); T(string.IsNullOrWhiteSpace(nota.DocumentoCliente) ? "S/N" : nota.DocumentoCliente, normal, left + 340, y);
        y += 22; T("Dirección:", bold, left, y); T(string.IsNullOrWhiteSpace(nota.DireccionCliente) ? "—" : nota.DireccionCliente, normal, left + 70, y);
        T("Pedido:", bold, left + 285, y); T(pedido, normal, left + 340, y);
        y += 22; T("Entregado el:", bold, left, y); T(entregado?.AddHours(-4).ToString("dd/MM/yyyy HH:mm", Cultura) ?? "—", normal, left + 70, y);
        y += 30;
        double[] widths = [42, 52, 220, 75, 85];
        string[] heads = ["Cant.", "Unidad", "Concepto", "P. unit.", "Subtotal"];
        double x = left; g.DrawRectangle(XBrushes.LightGray, left, y - 13, widths.Sum(), 22);
        for (int i = 0; i < heads.Length; i++) { T(heads[i], bold, x + 3, y + 1); x += widths[i]; }
        y += 15;
        foreach (var l in nota.Lineas.OrderBy(a => a.Orden))
        {
            if (y > page.Height.Point - 145) break;
            x = left;
            string[] cells = [l.Cantidad.ToString("0.###", Cultura), l.Unidad, l.Concepto,
                l.PrecioUnitario.ToString("N2", Cultura), l.Subtotal.ToString("N2", Cultura)];
            for (int i = 0; i < cells.Length; i++) { T(cells[i], normal, x + 3, y); x += widths[i]; }
            g.DrawLine(XPens.LightGray, left, y + 5, right, y + 5); y += 22;
        }
        y += 14;
        T("TOTAL Bs " + nota.Total.ToString("N2", Cultura), bold, right - 145, y); y += 22;
        T("Son: " + ImporteEnLetras.Bolivianos(nota.Total), bold, left, y); y += 20;
        T("Pagado a la fecha: Bs " + pagado.ToString("N2", Cultura), normal, left, y); y += 17;
        T("Saldo: Bs " + saldo.ToString("N2", Cultura), bold, left, y);
        if (nota.Anulada)
        {
            var estado = g.Save();
            g.RotateAtTransform(-25, new XPoint(page.Width.Point / 2, page.Height.Point / 2));
            g.DrawString("ANULADA", new XFont("SGCP-Reporte", 42, XFontStyleEx.Bold),
                new XSolidBrush(XColor.FromArgb(150, 170, 0, 0)), new XPoint(page.Width.Point / 2 - 100, page.Height.Point / 2));
            g.Restore(estado);
            T("Motivo: " + nota.MotivoAnulacion, bold, left, y + 22);
        }
        var firmaY = page.Height.Point - 68;
        g.DrawLine(XPens.Black, left + 25, firmaY, left + 190, firmaY);
        g.DrawLine(XPens.Black, right - 190, firmaY, right - 25, firmaY);
        T("Entregué conforme", small, left + 70, firmaY + 14);
        T("Recibí conforme", small, right - 145, firmaY + 14);
        using var ms = new MemoryStream(); doc.Save(ms); return ms.ToArray();
    }
}
