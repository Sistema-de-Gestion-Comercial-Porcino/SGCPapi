namespace SGCP.Api.Comun;

/// <summary>
/// Sprint 6 · Convierte el agente de usuario del navegador (o el nombre que envía la app) en un texto corto que la
/// persona reconozca en «Mi cuenta → Sesiones abiertas», por ejemplo «Chrome en Windows» o «App SGCP en Android».
/// </summary>
public static class Dispositivos
{
    public static string Describir(string? agente)
    {
        var a = (agente ?? "").Trim();
        if (a.Length == 0)
            return "Dispositivo sin identificar";
        // La app móvil envía su propio nombre («App SGCP · Android 14»): se respeta tal cual.
        if (a.StartsWith("App ", StringComparison.OrdinalIgnoreCase))
            return Cortar(a.Replace(" · ", " en "));
        string navegador = a switch
        {
            _ when a.Contains("Edg/") => "Edge",
            _ when a.Contains("OPR/") || a.Contains("Opera") => "Opera",
            _ when a.Contains("SamsungBrowser") => "Samsung Internet",
            _ when a.Contains("Firefox/") || a.Contains("FxiOS") => "Firefox",
            _ when a.Contains("Chrome/") || a.Contains("CriOS") => "Chrome",
            _ when a.Contains("Safari/") => "Safari",
            _ => "Navegador",
        };
        string sistema = a switch
        {
            _ when a.Contains("iPhone") => "iPhone",
            _ when a.Contains("iPad") => "iPad",
            _ when a.Contains("Android") => "Android",
            _ when a.Contains("Windows") => "Windows",
            _ when a.Contains("Mac OS X") || a.Contains("Macintosh") => "Mac",
            _ when a.Contains("CrOS") => "Chromebook",
            _ when a.Contains("Linux") => "Linux",
            _ => "",
        };
        return navegador == "Navegador" && sistema == "" ? "Dispositivo sin identificar"
            : sistema == "" ? navegador : $"{navegador} en {sistema}";
    }

    private static string Cortar(string texto) => texto.Length <= 120 ? texto : texto[..120];
}
