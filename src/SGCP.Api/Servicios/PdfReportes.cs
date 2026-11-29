using System.Globalization;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using SGCP.Api.Patrones.Reportes;

namespace SGCP.Api.Servicios;

/// <summary>Presentación PDF de RF15. No altera la tabla, los permisos ni los datos del reporte.</summary>
internal static class PdfReportes
{
    private static readonly CultureInfo Cultura = CultureInfo.GetCultureInfo("es-BO");
    private static readonly XColor Verde = XColor.FromArgb(0x17, 0x4b, 0x3e);
    private static readonly XColor Tinta = XColor.FromArgb(0x20, 0x36, 0x30);
    private static readonly XColor Gris = XColor.FromArgb(0x66, 0x73, 0x6d);
    private static readonly XColor Borde = XColor.FromArgb(0xdf, 0xe4, 0xdd);
    private static readonly XColor Papel = XColor.FromArgb(0xf5, 0xf1, 0xe7);
    private const double Margen = 36, Interlineado = 12, Relleno = 8;

    public static byte[] Crear(TablaReporte tabla, TipoReporte tipo, IReadOnlyList<string> filtros, DateTime generadoUtc)
    {
        using var documento = new PdfDocument();
        documento.Info.Title = "SGCP - " + tabla.Titulo;
        documento.Info.Author = "SGCP";
        using var logoDatos = typeof(PdfReportes).Assembly.GetManifestResourceStream("SGCP.Api.Recursos.sgcp-logo.png")
            ?? throw new InvalidOperationException("Falta el logo de los reportes.");
        using var logo = XImage.FromStream(logoDatos);
        var normal = new XFont("SGCP-Reporte", 8.5);
        var pequeno = new XFont("SGCP-Reporte", 7.5);
        var negrita = new XFont("SGCP-Reporte", 8.5, XFontStyleEx.Bold);
        var titulo = new XFont("SGCP-Reporte", 24, XFontStyleEx.Bold);
        var marca = new XFont("SGCP-Reporte", 20, XFontStyleEx.Bold);
        var nombre = tipo switch
        {
            TipoReporte.PRODUCCION => "Producción", TipoReporte.PAGOS => "Pagos y señas",
            _ => Cultura.TextInfo.ToTitleCase(tipo.ToString().ToLowerInvariant())
        };
        var columnas = tabla.Columnas.Select(c => c.EndsWith(" UTC", StringComparison.Ordinal) ? c[..^4] + " (Bolivia)" : c).ToArray();
        XGraphics? g = null;
        PdfPage pagina = null!;
        double ancho = 0, y = 0;
        double[] anchos = [];
        double Limite() => pagina.Height.Point - 64;

        void Texto(string texto, XFont fuente, XColor color, double x, double linea) =>
            g!.DrawString(texto, fuente, new XSolidBrush(color), x, linea);

        void CabeceraTabla()
        {
            var lineas = columnas.Select((c, i) => Partir(g!, negrita, c, anchos[i] - Relleno * 2)).ToArray();
            var alto = lineas.Max(l => l.Count) * Interlineado + 20;
            g!.DrawRectangle(new XSolidBrush(Verde), Margen, y, ancho, alto);
            var x = Margen;
            for (var i = 0; i < columnas.Length; i++)
            {
                for (var l = 0; l < lineas[i].Count; l++)
                    Texto(lineas[i][l], negrita, XColors.White, x + Relleno, y + 15 + l * Interlineado);
                x += anchos[i];
            }
            y += alto;
        }

        void NuevaPagina(bool primera = false)
        {
            g?.Dispose();
            pagina = documento.AddPage();
            pagina.Size = PdfSharp.PageSize.A4;
            pagina.Orientation = PdfSharp.PageOrientation.Landscape;
            g = XGraphics.FromPdfPage(pagina);
            ancho = pagina.Width.Point - Margen * 2;
            var pesos = tabla.Columnas.Select(Peso).ToArray();
            anchos = pesos.Select(p => ancho * p / pesos.Sum()).ToArray();
            g.DrawRoundedRectangle(new XSolidBrush(Papel), new XRect(Margen, 28, 54, 54), new XSize(10, 10));
            g.DrawImage(logo, Margen + 3, 31, 48, 48);
            Texto("SGCP", marca, Verde, Margen + 66, 49);
            Texto("Gestión comercial porcino", pequeno, Gris, Margen + 66, 64);
            g.DrawLine(new XPen(XColor.FromArgb(0xbf, 0x6b, 0x43), 2.5), Margen + 66, 75, Margen + 96, 75);
            var fecha = generadoUtc.AddHours(-4).ToString("dd/MM/yyyy HH:mm", Cultura);
            var derecha = pagina.Width.Point - Margen;
            Texto("GENERADO EN BOLIVIA", pequeno, Gris, derecha - g.MeasureString("GENERADO EN BOLIVIA", pequeno).Width, 43);
            Texto(fecha, negrita, Tinta, derecha - g.MeasureString(fecha, negrita).Width, 59);
            Texto(primera ? "Reporte de " + char.ToLower(nombre[0], Cultura) + nombre[1..] : nombre + " - continuación",
                primera ? titulo : negrita, Verde, Margen, primera ? 123 : 106);
            y = primera ? 148 : 122;
            if (primera)
            {
                // Los filtros se envuelven por su ancho real; no se imprimen identificadores internos.
                var columnaFiltro = (ancho - 40) / 2;
                var bloques = filtros.Select(f => Partir(g, pequeno, f, columnaFiltro - 8)).ToArray();
                var alturas = Enumerable.Range(0, (bloques.Length + 1) / 2)
                    .Select(i => Math.Max(bloques[i * 2].Count, i * 2 + 1 < bloques.Length ? bloques[i * 2 + 1].Count : 0) * 11 + 7).ToArray();
                var alto = alturas.Sum() + 34;
                g.DrawRoundedRectangle(new XSolidBrush(Papel), new XRect(Margen, y, ancho, alto), new XSize(8, 8));
                Texto("FILTROS APLICADOS", pequeno, Verde, Margen + 12, y + 18);
                var filaY = y + 36;
                for (var i = 0; i < bloques.Length; i++)
                {
                    for (var l = 0; l < bloques[i].Count; l++)
                        Texto(bloques[i][l], pequeno, Tinta, Margen + 12 + (i % 2) * (columnaFiltro + 16), filaY + l * 11);
                    if (i % 2 == 1) filaY += alturas[i / 2];
                }
                y += alto + 20;
                var activo = Array.IndexOf(tabla.Columnas, "Activo");
                if (tipo == TipoReporte.CLIENTES && activo >= 0)
                {
                    var activos = tabla.Filas.Count(f => f[activo] is true);
                    var metricas = new[] { ("CLIENTES", tabla.Filas.Count), ("ACTIVOS", activos), ("INACTIVOS", tabla.Filas.Count - activos) };
                    var celda = ancho / 3;
                    for (var i = 0; i < metricas.Length; i++)
                    {
                        Texto(metricas[i].Item1, pequeno, Gris, Margen + celda * i + 12, y + 12);
                        Texto(metricas[i].Item2.ToString(Cultura), new XFont("SGCP-Reporte", 20, XFontStyleEx.Bold), Verde, Margen + celda * i + 12, y + 37);
                        if (i > 0) g.DrawLine(new XPen(Borde), Margen + celda * i, y, Margen + celda * i, y + 40);
                    }
                    y += 62;
                }
                else
                {
                    Texto($"{tabla.Filas.Count:N0} {(tabla.Filas.Count == 1 ? "registro" : "registros")} en esta consulta", negrita, Tinta, Margen, y + 9);
                    if (tipo == TipoReporte.INVENTARIO)
                        Texto("Existencias actuales; el periodo filtra la fecha de producción del lote.", pequeno, Gris, Margen, y + 25);
                    y += tipo == TipoReporte.INVENTARIO ? 43 : 28;
                }
            }
            CabeceraTabla();
        }

        NuevaPagina(true);
        if (tabla.Filas.Count == 0)
        {
            Texto("No hay registros que coincidan con los filtros seleccionados.", normal, Gris, Margen + Relleno, y + 26);
            y += 44;
        }
        for (var fila = 0; fila < tabla.Filas.Count; fila++)
        {
            var valores = tabla.Filas[fila];
            var textos = valores.Select((valor, c) => Formato(valor, tabla.Columnas[c])).ToArray();
            var lineas = textos.Select((t, c) => Partir(g!, normal, t, anchos[c] - Relleno * 2)).ToArray();
            var cantidad = lineas.Max(l => l.Count);
            var altoCompleto = Math.Max(30, cantidad * Interlineado + Relleno * 2);
            if (y + altoCompleto > Limite() && (altoCompleto < Limite() - 170 || Limite() - y < 50)) NuevaPagina();
            var inicio = 0;
            while (inicio < cantidad)
            {
                var caben = (int)Math.Floor((Limite() - y - Relleno * 2) / Interlineado);
                if (caben < 1) { NuevaPagina(); continue; }
                var tomar = Math.Min(caben, cantidad - inicio);
                var alto = Math.Max(30, tomar * Interlineado + Relleno * 2);
                if (y + alto > Limite()) { NuevaPagina(); continue; }
                g!.DrawRectangle(new XSolidBrush(fila % 2 == 0 ? XColors.White : XColor.FromArgb(0xf5, 0xf7, 0xf3)), Margen, y, ancho, alto);
                var x = Margen;
                for (var c = 0; c < columnas.Length; c++)
                {
                    if (inicio == 0 && tabla.Columnas[c] == "Activo" && valores[c] is bool activo)
                    {
                        var anchoEtiqueta = Math.Min(30, anchos[c] - 12);
                        var centro = x + anchos[c] / 2;
                        g.DrawRoundedRectangle(new XSolidBrush(activo ? XColor.FromArgb(0xe8, 0xf0, 0xe6) : XColor.FromArgb(0xed, 0xee, 0xeb)),
                            new XRect(centro - anchoEtiqueta / 2, y + (alto - 17) / 2, anchoEtiqueta, 17), new XSize(5, 5));
                        Texto(textos[c], pequeno, activo ? Verde : Gris, centro - g.MeasureString(textos[c], pequeno).Width / 2, y + alto / 2 + 2.5);
                    }
                    else for (var l = inicio; l < Math.Min(lineas[c].Count, inicio + tomar); l++)
                    {
                        var texto = lineas[c][l];
                        var derecha = valores[c] is decimal or int or long;
                        Texto(texto, normal, Tinta, derecha ? x + anchos[c] - Relleno - g.MeasureString(texto, normal).Width : x + Relleno,
                            y + 18 + (l - inicio) * Interlineado);
                    }
                    x += anchos[c];
                }
                g.DrawLine(new XPen(Borde, .5), Margen, y + alto, Margen + ancho, y + alto);
                y += alto;
                inicio += tomar;
                if (inicio < cantidad) NuevaPagina();
            }
        }
        g?.Dispose();
        for (var i = 0; i < documento.PageCount; i++)
        {
            var p = documento.Pages[i];
            using var pie = XGraphics.FromPdfPage(p, XGraphicsPdfPageOptions.Append);
            pie.DrawLine(new XPen(Borde), Margen, p.Height.Point - 42, p.Width.Point - Margen, p.Height.Point - 42);
            pie.DrawString("SGCP · Gestión comercial porcino", pequeno, new XSolidBrush(Gris), Margen, p.Height.Point - 26);
            var texto = $"Página {i + 1} de {documento.PageCount}";
            pie.DrawString(texto, pequeno, new XSolidBrush(Gris), p.Width.Point - Margen - pie.MeasureString(texto, pequeno).Width, p.Height.Point - 26);
        }
        using var salida = new MemoryStream();
        documento.Save(salida, false);
        return salida.ToArray();
    }

    private static double Peso(string columna) => columna switch
    {
        "Nombre" or "Cliente" or "Producto" => 2.3,
        "Código" => 1.8,
        "Activo" or "Anulado" or "Versión" => .6,
        "Documento (CI/NIT)" or "Teléfono" or "Unidad" => 1.1,
        _ when columna.Contains("UTC") => 1.6,
        _ => 1.5
    };

    private static string Formato(object? valor, string columna) => valor switch
    {
        DateTime fecha => fecha.AddHours(-4).ToString("dd/MM/yyyy HH:mm", Cultura),
        decimal numero => numero.ToString(columna.EndsWith("Bs", StringComparison.Ordinal) ? "N2" : "0.###", Cultura),
        bool booleano => booleano ? "Sí" : "No",
        null => "—",
        _ => valor.ToString() ?? "—"
    };

    private static List<string> Partir(XGraphics g, XFont fuente, string texto, double ancho)
    {
        List<string> lineas = [];
        var actual = "";
        foreach (var caracter in texto.Replace("\r", ""))
        {
            if (caracter == '\n')
            {
                lineas.Add(actual.TrimEnd());
                actual = "";
            }
            else if (g.MeasureString(actual + caracter, fuente).Width > ancho)
            {
                var espacio = actual.LastIndexOf(' ');
                if (espacio > 0)
                {
                    lineas.Add(actual[..espacio].TrimEnd());
                    actual = actual[(espacio + 1)..] + caracter;
                }
                else
                {
                    lineas.Add(actual);
                    actual = caracter.ToString();
                }
            }
            else actual += caracter;
        }
        lineas.Add(actual);
        return lineas;
    }
}
