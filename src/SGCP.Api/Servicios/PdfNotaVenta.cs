using System.Globalization;
using PdfSharp.Drawing;
using PdfSharp.Fonts;
using PdfSharp.Pdf;
using SGCP.Api.Comun;
using SGCP.Api.Dominio.Entidades;

namespace SGCP.Api.Servicios;

/// <summary>
/// Nota de venta en carta vertical, blanco y negro. Documento sin valor fiscal: no representa ni sustituye una factura.
/// Si las líneas no caben, sigue en otra hoja repitiendo el encabezado de la tabla; el total y las firmas van al final.
/// Sprint 6: entre las firmas, el QR del seguimiento del pedido con su código, para que el cliente lo escanee.
/// </summary>
internal static class PdfNotaVenta
{
    private static readonly CultureInfo Cultura = CultureInfo.GetCultureInfo("es-BO");
    static PdfNotaVenta() { if (GlobalFontSettings.FontResolver is null) GlobalFontSettings.FontResolver = new FuenteReportes(); }

    public static byte[] Crear(NotaVenta nota, string pedido, DateTime? entregado, decimal pagado, decimal saldo, DatosNegocio negocio,
        (string Codigo, string Enlace)? seguimiento = null)
    {
        var credito = nota.Condicion == "CREDITO_ACORDADO";
        using var doc = new PdfDocument();
        doc.Info.Title = "Nota de venta " + nota.Codigo;
        doc.Info.Author = "SGCP";
        var normal = new XFont("SGCP-Reporte", 9);
        var small = new XFont("SGCP-Reporte", 8);
        var bold = new XFont("SGCP-Reporte", 9, XFontStyleEx.Bold);
        var title = new XFont("SGCP-Reporte", 15, XFontStyleEx.Bold);
        var negro = XBrushes.Black;

        // Cant. | Unidad | Concepto | P. unit. | Subtotal (suma 528 = ancho útil de carta con márgenes de 42)
        string[] titulos = ["Cant.", "Unidad", "Concepto", "P. unit.", "Subtotal"];
        double[] anchos = [50, 52, 266, 75, 85];
        bool[] numero = [true, false, false, true, true];
        const double alto = 15;

        PdfPage pagina = null!;
        XGraphics g = null!;
        double izq = 42, der = 0, y = 0, abajo = 0;
        var paginas = 0;

        void Texto(string s, XFont f, double x, double yy) => g.DrawString(s, f, negro, x, yy);
        void Derecha(string s, XFont f, double x, double ancho, double yy) => g.DrawString(s, f, negro, new XRect(x, yy - 9, ancho, 12), XStringFormats.TopRight);

        // Corta el concepto en renglones que caben en la columna, sin perder texto.
        List<string> Renglones(string s, XFont f, double ancho)
        {
            var renglones = new List<string>();
            var actual = "";
            foreach (var palabra in (s ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                var prueba = actual.Length == 0 ? palabra : actual + " " + palabra;
                if (g.MeasureString(prueba, f).Width <= ancho) { actual = prueba; continue; }
                if (actual.Length > 0) renglones.Add(actual);
                actual = palabra;
                // Una palabra sola más ancha que la columna se parte por caracteres.
                while (g.MeasureString(actual, f).Width > ancho && actual.Length > 1)
                {
                    var corte = actual.Length - 1;
                    while (corte > 1 && g.MeasureString(actual[..corte], f).Width > ancho) corte--;
                    renglones.Add(actual[..corte]);
                    actual = actual[corte..];
                }
            }
            if (actual.Length > 0 || renglones.Count == 0) renglones.Add(actual);
            return renglones;
        }

        void EncabezadoTabla()
        {
            g.DrawRectangle(XPens.Black, izq, y, anchos.Sum(), alto + 3);
            var x = izq;
            for (var i = 0; i < titulos.Length; i++)
            {
                if (numero[i]) Derecha(titulos[i], bold, x + 3, anchos[i] - 6, y + 12);
                else Texto(titulos[i], bold, x + 3, y + 12);
                x += anchos[i];
                if (i < titulos.Length - 1) g.DrawLine(XPens.Black, x, y, x, y + alto + 3);
            }
            y += alto + 3;
        }

        void NuevaPagina()
        {
            g?.Dispose();
            pagina = doc.AddPage();
            pagina.Size = PdfSharp.PageSize.Letter;
            g = XGraphics.FromPdfPage(pagina);
            der = pagina.Width.Point - 42;
            abajo = pagina.Height.Point - 50;
            paginas++;
            y = 48;
            if (paginas == 1)
            {
                // Datos del negocio a la izquierda (sin inventar nada si no están configurados).
                if (string.IsNullOrWhiteSpace(negocio.Nombre)) Texto("SGCP · Gestión comercial porcino", bold, izq, y + 4);
                else
                {
                    Texto(negocio.Nombre, bold, izq, y + 4);
                    var linea = y + 16;
                    if (!string.IsNullOrWhiteSpace(negocio.Direccion)) { Texto(negocio.Direccion, small, izq, linea); linea += 11; }
                    if (!string.IsNullOrWhiteSpace(negocio.Telefono)) Texto("Tel. " + negocio.Telefono, small, izq, linea);
                }
                // Recuadro a la derecha: NOTA DE VENTA, número y fecha de Bolivia.
                const double ancho = 190;
                g.DrawRectangle(XPens.Black, der - ancho, y - 8, ancho, 58);
                g.DrawString("NOTA DE VENTA", title, negro, new XRect(der - ancho, y - 4, ancho, 18), XStringFormats.TopCenter);
                g.DrawString("N.º " + nota.Codigo, bold, negro, new XRect(der - ancho, y + 16, ancho, 12), XStringFormats.TopCenter);
                g.DrawString(HoraBolivia.Local(nota.Fecha).ToString("dd/MM/yyyy HH:mm", Cultura) + " (hora de Bolivia)", small, negro,
                    new XRect(der - ancho, y + 31, ancho, 12), XStringFormats.TopCenter);
                y += 66;
                g.DrawLine(XPens.Black, izq, y, der, y);
                Texto("Documento sin valor fiscal. No reemplaza a la factura.", bold, izq, y + 14);
                y += 28;
                g.DrawRectangle(XPens.Black, izq, y - 12, der - izq, 54);
                Texto("Señor(es):", bold, izq + 6, y + 2); Texto(nota.NombreCliente, normal, izq + 84, y + 2);
                Texto("NIT/CI:", bold, izq + 330, y + 2); Texto(string.IsNullOrWhiteSpace(nota.DocumentoCliente) ? "S/N" : nota.DocumentoCliente, normal, izq + 375, y + 2);
                Texto("Dirección:", bold, izq + 6, y + 17); Texto(string.IsNullOrWhiteSpace(nota.DireccionCliente) ? "—" : nota.DireccionCliente, normal, izq + 84, y + 17);
                Texto("Pedido:", bold, izq + 330, y + 17); Texto(pedido, normal, izq + 375, y + 17);
                Texto("Entregado el:", bold, izq + 6, y + 32);
                Texto(entregado is { } e ? HoraBolivia.Local(e).ToString("dd/MM/yyyy HH:mm", Cultura) : "—", normal, izq + 84, y + 32);
                if (nota.Condicion is not null)
                {
                    Texto("Venta:", bold, izq + 330, y + 32);
                    Texto(credito ? "Al crédito" : "Al contado", normal, izq + 375, y + 32);
                }
                y += 52;
            }
            else
            {
                Texto($"Nota de venta {nota.Codigo} (continuación)", bold, izq, y);
                y += 14;
            }
            if (nota.Anulada) Sello();
        }

        // Sello «ANULADA» en diagonal, gris (blanco y negro), en cada hoja.
        void Sello()
        {
            var estado = g.Save();
            g.RotateAtTransform(-30, new XPoint(pagina.Width.Point / 2, pagina.Height.Point / 2));
            g.DrawString("ANULADA", new XFont("SGCP-Reporte", 54, XFontStyleEx.Bold), new XSolidBrush(XColor.FromArgb(70, 0, 0, 0)),
                new XRect(0, pagina.Height.Point / 2 - 30, pagina.Width.Point, 60), XStringFormats.Center);
            g.Restore(estado);
        }

        NuevaPagina();
        EncabezadoTabla();
        foreach (var l in nota.Lineas.OrderBy(a => a.Orden))
        {
            var renglones = Renglones(l.Concepto, normal, anchos[2] - 6);
            var altoFila = Math.Max(alto, renglones.Count * 11 + 5);
            if (y + altoFila > abajo)
            {
                NuevaPagina();
                EncabezadoTabla();
            }
            g.DrawRectangle(XPens.Black, izq, y, anchos.Sum(), altoFila);
            var x = izq;
            string[] celdas = [l.Cantidad.ToString("0.###", Cultura), l.Unidad, "", l.PrecioUnitario.ToString("N2", Cultura), l.Subtotal.ToString("N2", Cultura)];
            for (var i = 0; i < celdas.Length; i++)
            {
                if (i == 2) for (var r = 0; r < renglones.Count; r++) Texto(renglones[r], normal, x + 3, y + 11 + r * 11);
                else if (numero[i]) Derecha(celdas[i], normal, x + 3, anchos[i] - 6, y + 11);
                else Texto(celdas[i], normal, x + 3, y + 11);
                x += anchos[i];
                if (i < celdas.Length - 1) g.DrawLine(XPens.Black, x, y, x, y + altoFila);
            }
            y += altoFila;
        }

        // Total, importe en letras, pagos, motivo de anulación y firmas: siempre juntos, en una hoja nueva si no caben.
        var altoPie = 150 + (nota.Anulada ? 16 : 0) + (credito ? 44 : 0);
        if (y + altoPie > abajo) NuevaPagina();
        y += 18;
        var xTotal = izq + anchos[0] + anchos[1] + anchos[2];
        g.DrawRectangle(XPens.Black, xTotal, y - 12, anchos[3] + anchos[4], 18);
        Texto("TOTAL Bs", bold, xTotal + 4, y + 1);
        Derecha(nota.Total.ToString("N2", Cultura), bold, xTotal + anchos[3], anchos[4] - 6, y + 1);
        y += 22;
        Texto("Son: " + ImporteEnLetras.Bolivianos(nota.Total), bold, izq, y); y += 17;
        string Bs(decimal importe) => "Bs " + importe.ToString("N2", Cultura);
        if (nota.Condicion is null)
        {
            // Notas emitidas antes del Sprint 6: no guardaron cómo se vendió; se muestra el estado de pago de hoy.
            Texto("Pagado a la fecha: " + Bs(pagado), normal, izq, y); y += 14;
            Texto("Saldo: " + Bs(saldo), bold, izq, y);
        }
        else if (!credito)
        {
            Texto("Venta al contado · pagado al entregar: " + Bs(nota.PagadoAlEmitir ?? 0), bold, izq, y);
            if (nota.SaldoAlEmitir > 0) { y += 14; Texto("Por cobrar: " + Bs(nota.SaldoAlEmitir.Value), bold, izq, y); }
        }
        else
        {
            // La venta al crédito es una venta: se entrega y se documenta hoy; el saldo queda como deuda del cliente.
            var vence = nota.Vencimiento is { } v ? HoraBolivia.Local(v).ToString("dd/MM/yyyy", Cultura) : "la fecha acordada";
            Texto($"Venta al crédito · a cuenta: {Bs(nota.PagadoAlEmitir ?? 0)} · saldo a crédito: {Bs(nota.SaldoAlEmitir ?? 0)} · vence: {vence}", bold, izq, y);
            y += 14;
            Texto($"Pagos registrados hasta hoy: {Bs(pagado)} · saldo hoy: {Bs(saldo)}. Cada pago lleva su recibo (REC-…).", small, izq, y);
            y += 24;
            foreach (var renglon in Renglones($"Reconozco adeudar {Bs(nota.SaldoAlEmitir ?? 0)} ({ImporteEnLetras.Bolivianos(nota.SaldoAlEmitir ?? 0)}) por la mercadería de esta nota, que pagaré hasta el {vence}.", normal, der - izq))
            { Texto(renglon, normal, izq, y); y += 12; }
        }
        if (nota.Anulada) { y += 16; Texto("Motivo de la anulación: " + nota.MotivoAnulacion, bold, izq, y); }
        var firmaY = Math.Max(y + 60, abajo - 14);
        g.DrawLine(XPens.Black, izq + 25, firmaY, izq + 190, firmaY);
        g.DrawLine(XPens.Black, der - 190, firmaY, der - 25, firmaY);
        g.DrawString("Entregué conforme", small, negro, new XRect(izq + 25, firmaY + 4, 165, 12), XStringFormats.TopCenter);
        g.DrawString(credito ? "Recibí conforme y reconozco la deuda" : "Recibí conforme", small, negro, new XRect(der - 210, firmaY + 4, 205, 12), XStringFormats.TopCenter);

        // QR del seguimiento entre las dos firmas: lleva a la página pública del pedido, sin precios ni datos de contacto.
        if (seguimiento is { } s && !nota.Anulada)
        {
            const double lado = 64;
            var centro = (izq + der) / 2;
            DibujarQr(g, CodigoQr.Matriz(s.Enlace), centro - lado / 2, firmaY - 50, lado);
            g.DrawString("Sigue tu pedido", small, negro, new XRect(centro - 80, firmaY + 18, 160, 10), XStringFormats.TopCenter);
            g.DrawString(CodigoSeguimiento.Mostrar(s.Codigo), new XFont("SGCP-Reporte", 7, XFontStyleEx.Bold), negro,
                new XRect(centro - 80, firmaY + 28, 160, 10), XStringFormats.TopCenter);
        }

        // Número de hoja cuando hay más de una (la última hoja aún tiene su XGraphics abierto).
        g.Dispose();
        if (paginas > 1)
            for (var i = 0; i < doc.PageCount; i++)
            {
                using var gp = XGraphics.FromPdfPage(doc.Pages[i]);
                gp.DrawString($"Hoja {i + 1} de {paginas}", small, negro, new XRect(izq, doc.Pages[i].Height.Point - 33, der - izq, 12), XStringFormats.TopRight);
            }
        using var ms = new MemoryStream(); doc.Save(ms); return ms.ToArray();
    }

    /// <summary>Dibuja el QR con cuadros negros (los módulos seguidos de una fila van en un solo rectángulo) sobre fondo blanco.</summary>
    private static void DibujarQr(XGraphics g, bool[,] m, double x, double y, double lado)
    {
        var n = m.GetLength(0);
        var modulo = lado / n;
        g.DrawRectangle(XBrushes.White, x - 2 * modulo, y - 2 * modulo, lado + 4 * modulo, lado + 4 * modulo);
        for (var fila = 0; fila < n; fila++)
            for (var col = 0; col < n; col++)
            {
                if (!m[fila, col]) continue;
                var inicio = col;
                while (col + 1 < n && m[fila, col + 1]) col++;
                // Un poco de solape evita líneas blancas finas entre módulos al imprimir.
                g.DrawRectangle(XBrushes.Black, x + inicio * modulo, y + fila * modulo, (col - inicio + 1) * modulo + 0.05, modulo + 0.05);
            }
    }
}
