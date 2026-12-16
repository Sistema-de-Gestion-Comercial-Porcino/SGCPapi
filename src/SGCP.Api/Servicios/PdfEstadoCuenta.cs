using System.Globalization;
using PdfSharp.Drawing;
using PdfSharp.Fonts;
using PdfSharp.Pdf;
using SGCP.Api.Comun;

namespace SGCP.Api.Servicios;

/// <summary>Datos del negocio para el encabezado (sección Negocio de appsettings.json; vacíos si el propietario no los cargó).</summary>
public record DatosNegocio(string Nombre, string Direccion, string Telefono)
{
    public static DatosNegocio Desde(IConfiguration c) =>
        new(c["Negocio:Nombre"] ?? "", c["Negocio:Direccion"] ?? "", c["Negocio:Telefono"] ?? "");
}

/// <summary>Estado de cuenta del cliente en blanco y negro. Documento sin valor fiscal.</summary>
internal static class PdfEstadoCuenta
{
    private static readonly CultureInfo Cultura = CultureInfo.GetCultureInfo("es-BO");

    static PdfEstadoCuenta()
    {
        if (GlobalFontSettings.FontResolver is null)
            GlobalFontSettings.FontResolver = new FuenteReportes();
    }

    public static byte[] Crear(EstadoCuenta e, DatosNegocio negocio)
    {
        using var doc = new PdfDocument();
        doc.Info.Title = "Estado de cuenta " + e.Cliente;
        doc.Info.Author = "SGCP";
        var normal = new XFont("SGCP-Reporte", 8.5);
        var small = new XFont("SGCP-Reporte", 7.5);
        var bold = new XFont("SGCP-Reporte", 8.5, XFontStyleEx.Bold);
        var title = new XFont("SGCP-Reporte", 16, XFontStyleEx.Bold);
        var negro = XBrushes.Black;

        // Fecha | Documento | Concepto | Debe | Haber | Saldo
        string[] titulos = ["Fecha", "Documento", "Concepto", "Debe", "Haber", "Saldo"];
        double[] anchos = [58, 104, 165, 58, 58, 68]; // suma 511 = ancho útil de A4 con márgenes de 42
        bool[] numero = [false, false, false, true, true, true];

        PdfPage pagina = null!;
        XGraphics g = null!;
        double izq = 42, der = 0, y = 0;
        var numeroPagina = 0;

        void Texto(string s, XFont f, double x, double yy) => g.DrawString(s, f, negro, x, yy);
        string Recortar(string s, XFont f, double ancho)
        {
            if (g.MeasureString(s, f).Width <= ancho) return s;
            while (s.Length > 1 && g.MeasureString(s + "…", f).Width > ancho) s = s[..^1];
            return s + "…";
        }
        void Celda(int i, double x, string s, XFont f)
        {
            var ancho = anchos[i] - 6;
            s = Recortar(s, f, ancho);
            if (numero[i]) g.DrawString(s, f, negro, new XRect(x + 3, y - 9, ancho, 12), XStringFormats.TopRight);
            else Texto(s, f, x + 3, y);
        }
        void EncabezadoTabla()
        {
            g.DrawRectangle(XPens.Black, izq, y - 12, anchos.Sum(), 18);
            var x = izq;
            for (var i = 0; i < titulos.Length; i++) { Celda(i, x, titulos[i], bold); x += anchos[i]; }
            y += 16;
        }
        void NuevaPagina()
        {
            g?.Dispose();
            pagina = doc.AddPage();
            pagina.Size = PdfSharp.PageSize.A4;
            g = XGraphics.FromPdfPage(pagina);
            der = pagina.Width.Point - 42;
            numeroPagina++;
            y = 48;
            if (numeroPagina == 1)
            {
                // Encabezado del negocio: sin inventar datos si no están configurados.
                if (string.IsNullOrWhiteSpace(negocio.Nombre)) Texto("SGCP · Gestión comercial porcino", bold, izq, y);
                else
                {
                    Texto(negocio.Nombre, bold, izq, y);
                    if (!string.IsNullOrWhiteSpace(negocio.Direccion)) Texto(negocio.Direccion, small, izq, y + 12);
                    if (!string.IsNullOrWhiteSpace(negocio.Telefono)) Texto("Tel. " + negocio.Telefono, small, izq, y + 23);
                }
                g.DrawString("ESTADO DE CUENTA", title, negro, new XRect(izq, y - 14, der - izq, 20), XStringFormats.TopRight);
                g.DrawString($"Del {e.Desde:dd/MM/yyyy} al {e.Hasta:dd/MM/yyyy}", normal, negro, new XRect(izq, y + 10, der - izq, 12), XStringFormats.TopRight);
                y += 36;
                g.DrawLine(XPens.Black, izq, y, der, y);
                Texto("Documento sin valor fiscal. No reemplaza a la factura.", bold, izq, y + 14);
                y += 30;
                g.DrawRectangle(XPens.Black, izq, y - 12, der - izq, 34);
                Texto("Cliente:", bold, izq + 6, y + 2); Texto(e.Cliente, normal, izq + 60, y + 2);
                Texto("NIT/CI:", bold, izq + 6, y + 16); Texto(string.IsNullOrWhiteSpace(e.DocumentoCliente) ? "S/N" : e.DocumentoCliente, normal, izq + 60, y + 16);
                Texto("Emitido:", bold, izq + 300, y + 2);
                Texto(HoraBolivia.Local(DateTime.UtcNow).ToString("dd/MM/yyyy HH:mm", Cultura) + " (hora de Bolivia)", normal, izq + 345, y + 2);
                y += 44;
            }
            else
            {
                Texto($"Estado de cuenta · {e.Cliente} · del {e.Desde:dd/MM/yyyy} al {e.Hasta:dd/MM/yyyy} (continuación)", bold, izq, y);
                y += 22;
            }
            EncabezadoTabla();
        }

        NuevaPagina();
        string Bs(decimal v) => v == 0 ? "" : v.ToString("N2", Cultura);
        foreach (var m in e.Movimientos)
        {
            // Si la fila no cabe, sigue en otra página repitiendo el encabezado de la tabla.
            if (y > pagina.Height.Point - 70) NuevaPagina();
            var anterior = m.Concepto == ServicioEstadoCuenta.SaldoAnterior && m.Documento == "—";
            string[] celdas = [anterior ? "" : HoraBolivia.Local(m.Fecha).ToString("dd/MM/yyyy", Cultura), m.Documento, m.Concepto,
                Bs(m.Debe), Bs(m.Haber), m.Saldo.ToString("N2", Cultura)];
            var x = izq;
            for (var i = 0; i < celdas.Length; i++) { Celda(i, x, celdas[i], anterior ? bold : normal); x += anchos[i]; }
            g.DrawLine(XPens.Black, izq, y + 5, izq + anchos.Sum(), y + 5);
            y += 16;
        }
        if (e.Movimientos.Count == 0) { Texto("Sin movimientos en el periodo.", normal, izq + 3, y); y += 16; }

        if (y > pagina.Height.Point - 190) NuevaPagina();
        y += 8;
        var xTotales = izq + anchos[0] + anchos[1] + anchos[2];
        Texto("Totales del periodo", bold, izq + anchos[0] + anchos[1] + 3, y);
        g.DrawString(e.TotalDebe.ToString("N2", Cultura), bold, negro, new XRect(xTotales + 3, y - 9, anchos[3] - 6, 12), XStringFormats.TopRight);
        g.DrawString(e.TotalHaber.ToString("N2", Cultura), bold, negro, new XRect(xTotales + anchos[3] + 3, y - 9, anchos[4] - 6, 12), XStringFormats.TopRight);
        y += 24;
        g.DrawRectangle(XPens.Black, izq, y - 13, der - izq, 38);
        Texto("Saldo a la fecha: Bs " + e.Saldo.ToString("N2", Cultura), bold, izq + 6, y + 2);
        Texto("Son: " + e.SaldoEnLetras, normal, izq + 6, y + 18);
        y += 42;

        var pendientes = e.Pedidos.ToList();
        if (pendientes.Count > 0)
        {
            Texto("Pedidos con saldo pendiente", bold, izq, y); y += 14;
            foreach (var p in pendientes)
            {
                if (y > pagina.Height.Point - 50) NuevaPagina();
                var pedido = p.NotaVenta is null ? p.Pedido : $"{p.Pedido} · {p.NotaVenta}";
                var vence = p.Vencimiento is { } v ? "vence " + HoraBolivia.Dia(v).ToString("dd/MM/yyyy", Cultura) : "sin vencimiento acordado";
                var atraso = p.Vencido ? $" · VENCIDO, {p.DiasAtraso} día{(p.DiasAtraso == 1 ? "" : "s")} de atraso" : "";
                Texto($"{pedido}: saldo Bs {p.Saldo.ToString("N2", Cultura)} · {vence}{atraso}", p.Vencido ? bold : normal, izq + 6, y);
                y += 13;
            }
        }

        g.Dispose();
        using var ms = new MemoryStream();
        doc.Save(ms);
        return ms.ToArray();
    }
}
