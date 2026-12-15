namespace SGCP.Api.Comun;

/// <summary>Importe en letras para los documentos comerciales: «CIENTO CATORCE 00/100 BOLIVIANOS».</summary>
public static class ImporteEnLetras
{
    private static readonly string[] Unidades =
    {
        "CERO", "UN", "DOS", "TRES", "CUATRO", "CINCO", "SEIS", "SIETE", "OCHO", "NUEVE", "DIEZ",
        "ONCE", "DOCE", "TRECE", "CATORCE", "QUINCE", "DIECISÉIS", "DIECISIETE", "DIECIOCHO", "DIECINUEVE",
        "VEINTE", "VEINTIÚN", "VEINTIDÓS", "VEINTITRÉS", "VEINTICUATRO", "VEINTICINCO", "VEINTISÉIS",
        "VEINTISIETE", "VEINTIOCHO", "VEINTINUEVE"
    };

    private static readonly string[] Decenas =
    {
        "", "", "", "TREINTA", "CUARENTA", "CINCUENTA", "SESENTA", "SETENTA", "OCHENTA", "NOVENTA"
    };

    private static readonly string[] Centenas =
    {
        "", "CIENTO", "DOSCIENTOS", "TRESCIENTOS", "CUATROCIENTOS", "QUINIENTOS", "SEISCIENTOS",
        "SETECIENTOS", "OCHOCIENTOS", "NOVECIENTOS"
    };

    public static string Bolivianos(decimal importe)
    {
        if (importe < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(importe), "El importe no puede ser negativo.");
        }

        var redondeado = Math.Round(importe, 2, MidpointRounding.AwayFromZero);
        var entero = (long)decimal.Truncate(redondeado);
        var centavos = (int)((redondeado - entero) * 100m);
        return $"{Palabras(entero)} {centavos:00}/100 BOLIVIANOS";
    }

    /// <summary>Entero en palabras, en mayúsculas y apocopado delante de BOLIVIANOS («UN», «VEINTIÚN»).</summary>
    private static string Palabras(long n)
    {
        if (n == 0)
        {
            return Unidades[0];
        }

        if (n >= 1_000_000)
        {
            var millones = n / 1_000_000;
            var resto = n % 1_000_000;
            var texto = millones == 1 ? "UN MILLÓN" : $"{Palabras(millones)} MILLONES";
            return resto == 0 ? texto : $"{texto} {Palabras(resto)}";
        }

        if (n >= 1000)
        {
            var miles = n / 1000;
            var resto = n % 1000;
            var texto = miles == 1 ? "MIL" : $"{Palabras(miles)} MIL";
            return resto == 0 ? texto : $"{texto} {Palabras(resto)}";
        }

        return Menor1000((int)n);
    }

    private static string Menor1000(int n)
    {
        if (n == 100)
        {
            return "CIEN";
        }

        var partes = new List<string>();
        if (n >= 100)
        {
            partes.Add(Centenas[n / 100]);
            n %= 100;
        }

        if (n == 0)
        {
            return string.Join(' ', partes);
        }

        if (n < 30)
        {
            partes.Add(Unidades[n]);
        }
        else
        {
            var unidad = n % 10;
            partes.Add(unidad == 0 ? Decenas[n / 10] : $"{Decenas[n / 10]} Y {Unidades[unidad]}");
        }

        return string.Join(' ', partes);
    }
}
