using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using SGCP.Api.Comun;
using SGCP.Api.Datos;
using SGCP.Api.Dominio.Entidades;
using SGCP.Api.Seguridad;

namespace SGCP.Api.Servicios;

/// <summary>Una plantilla de fábrica: su texto, las variables que admite y las que no pueden faltar.</summary>
public record DefinicionPlantilla(string Clave, string Nombre, string Uso, string Defecto, string[] Variables, string[] Obligatorias);

public record PlantillaRespuesta(string Clave, string Nombre, string Uso, string Texto, string Defecto, IReadOnlyList<string> Variables,
    IReadOnlyList<string> Obligatorias, bool Personalizada, DateTime? ActualizadaEn, string Ejemplo);

/// <summary>
/// Sprint 6 · Plantillas de los mensajes de WhatsApp. El negocio cambia el texto en la web; lo que va entre llaves se reemplaza
/// con los datos de cada cliente. Lo que no se cambió usa el texto de fábrica, y se puede volver a él.
/// </summary>
public partial class ServicioPlantillas(SgcpContext db, UnidadTrabajo unidad, ActorActual actor, ServicioAuditoria auditoria, TimeProvider reloj)
{
    public static readonly IReadOnlyList<DefinicionPlantilla> Catalogo =
    [
        new("PEDIDO_ESTADO", "Aviso del pedido", "Al preparar, despachar o entregar un pedido («Avisar al cliente») y en «Por avisar».",
            "Hola {cliente}, tu pedido {pedido} {estado} Puedes seguirlo aquí: {enlace} (código {codigo}).",
            ["cliente", "pedido", "estado", "enlace", "codigo"], ["enlace"]),
        new("COBRO_VENCIDO", "Cobro vencido", "Recordatorios de cobro y «Por avisar», cuando el crédito ya venció.",
            "Hola {cliente}, le recordamos que el pedido {pedido} venció el {fecha} y tiene un saldo de Bs {saldo}. Por favor, regularice su pago. Gracias.",
            ["cliente", "pedido", "fecha", "saldo"], ["saldo"]),
        new("COBRO_POR_VENCER", "Cobro por vencer", "Recordatorios de cobro y «Por avisar», cuando el crédito vence en los próximos días.",
            "Hola {cliente}, le recordamos que el pedido {pedido} vence el {fecha} con un saldo de Bs {saldo}. Gracias por su preferencia.",
            ["cliente", "pedido", "fecha", "saldo"], ["saldo"]),
        new("PRODUCTO_VOLVIO", "Volvió lo que esperaba", "«Lo que esperan» y «Por avisar», cuando vuelve un producto que el cliente pidió con «Avísame».",
            "Hola {cliente}, ya tenemos {producto}. ¿Te separamos? Responde a este mensaje y te lo preparamos. {enlace}",
            ["cliente", "producto", "enlace"], ["producto"]),
        new("FIDELIDAD", "Descuento de cliente fidelizado", "«Clientes fidelizados» y «Por avisar», para contarle al cliente su descuento.",
            "Hola {cliente}, gracias por su preferencia. Como cliente fidelizado, su próximo pedido tiene {porcentaje} % de descuento.",
            ["cliente", "porcentaje"], ["porcentaje"]),
        new("OFERTA_NUEVA", "Oferta o cupón", "«Por avisar», para contarle una oferta a los clientes que aceptaron recibirlas.",
            "Hola {cliente}, {oferta} hasta el {hasta}. Pídelo aquí: {enlace} (Si ya no quieres recibir ofertas, respóndenos y te sacamos de la lista.)",
            ["cliente", "oferta", "hasta", "enlace"], ["oferta"]),
        new("ATENCION", "Respuesta a una solicitud", "«Atención a clientes», al escribirle al cliente sobre lo que pidió.",
            "Hola {cliente}, recibimos tu mensaje: «{mensaje}». ",
            ["cliente", "mensaje"], []),
        new("INVITACION_PORTAL", "Invitación al portal", "Al invitar a un cliente a activar su cuenta.",
            "Hola {cliente}, ya eres cliente de nuestra chanchería. Activa tu cuenta para ver tus pedidos y tu saldo: entra a {enlace}, escribe tu teléfono y el código {codigo}. El código vale hasta el {vence} y sirve una sola vez.",
            ["cliente", "enlace", "codigo", "vence"], ["enlace", "codigo"]),
        new("RESUMEN_MES", "Resumen del mes", "«Cómo va tu negocio», para enviarte el resumen del mes por WhatsApp.",
            "Resumen de {mes}\nVendido: Bs {vendido} en {pedidos} pedidos ({comparacion}).\nCobrado: Bs {cobrado}. Por cobrar hoy: Bs {porCobrar}.\nLo que más se vendió: {masVendidos}.\nMejores clientes: {mejoresClientes}.\nSin movimiento en 60 días: {sinMovimiento}.",
            ["mes", "vendido", "pedidos", "comparacion", "cobrado", "porCobrar", "masVendidos", "mejoresClientes", "sinMovimiento"], [])
    ];

    /// <summary>Datos de muestra para la vista previa.</summary>
    private static readonly Dictionary<string, string> Muestra = new()
    {
        ["cliente"] = "María Quispe", ["pedido"] = "PED-0042", ["estado"] = "ya va en camino.", ["enlace"] = "https://tu-negocio.bo/Seguimiento/7D5MWX6JFARWNRNW",
        ["codigo"] = "7D5M-WX6J-FARW-NRNW", ["fecha"] = "15/12/2026", ["saldo"] = "240,00", ["producto"] = "Costilla de cerdo", ["porcentaje"] = "5",
        ["mensaje"] = "Necesito 40 kg de costilla para el sábado", ["vence"] = "27/12/2026", ["mes"] = "noviembre de 2026", ["vendido"] = "18.450,00",
        ["pedidos"] = "37", ["comparacion"] = "+12 % frente a octubre", ["cobrado"] = "16.900,00", ["porCobrar"] = "3.240,00",
        ["masVendidos"] = "Costilla (Bs 6.200,00), Lomo (Bs 4.100,00), Chorizo (Bs 1.900,00)",
        ["mejoresClientes"] = "Restaurante El Fogón (Bs 3.800,00), María Quispe (Bs 2.100,00)", ["sinMovimiento"] = "Manteca",
        ["oferta"] = "tenemos Costilla de cerdo con 10 % de descuento", ["hasta"] = "31/12/2026"
    };

    private Dictionary<string, string>? textos;

    public static DefinicionPlantilla Definicion(string clave) => Catalogo.FirstOrDefault(x => x.Clave == clave)
        ?? throw ReglaException.EnCampo("PLANTILLA_INVALIDA", "Esa plantilla no existe.", "Clave", clave, 404);

    /// <summary>Reemplaza cada {variable} por su valor; lo que no tiene valor queda como está.</summary>
    public static string Aplicar(string texto, IReadOnlyDictionary<string, string> datos) =>
        Variable().Replace(texto, m => datos.TryGetValue(m.Groups[1].Value, out var v) ? v : m.Value);

    /// <summary>El texto vigente (el cambiado por el negocio o el de fábrica). Se lee una vez por petición.</summary>
    public async Task<string> Texto(string clave)
    {
        textos ??= await db.PlantillasMensaje.AsNoTracking().ToDictionaryAsync(x => x.Clave, x => x.Texto);
        return textos.TryGetValue(clave, out var texto) ? texto : Definicion(clave).Defecto;
    }

    public async Task<string> Mensaje(string clave, IReadOnlyDictionary<string, string> datos) => Aplicar(await Texto(clave), datos);

    public async Task<IReadOnlyList<PlantillaRespuesta>> Listar()
    {
        if (actor.Comprador)
            throw new ReglaException("SIN_PERMISO", "Las plantillas son del personal.", 403);
        var guardadas = await db.PlantillasMensaje.AsNoTracking().ToDictionaryAsync(x => x.Clave);
        return Catalogo.Select(d => Respuesta(d, guardadas.GetValueOrDefault(d.Clave))).ToList();
    }

    public Task<PlantillaRespuesta> Guardar(string clave, string texto) => unidad.Ejecutar(async () =>
    {
        var d = Definicion(clave);
        texto = (texto ?? "").Replace("\r\n", "\n").Trim();
        Validar(d, texto);
        var p = await db.PlantillasMensaje.FindAsync(clave);
        if (p is null)
            db.PlantillasMensaje.Add(p = new PlantillaMensaje { Clave = clave });
        p.Texto = texto;
        p.ActualizadaEn = reloj.GetUtcNow().UtcDateTime;
        p.ActualizadaPorId = actor.Id;
        auditoria.Registrar("CAMBIAR_PLANTILLA", "PlantillaMensaje", Id(clave));
        textos = null;
        return Respuesta(d, p);
    });

    public Task<PlantillaRespuesta> Restaurar(string clave) => unidad.Ejecutar(async () =>
    {
        var d = Definicion(clave);
        var p = await db.PlantillasMensaje.FindAsync(clave);
        if (p is not null)
        {
            db.PlantillasMensaje.Remove(p);
            auditoria.Registrar("RESTAURAR_PLANTILLA", "PlantillaMensaje", Id(clave));
        }
        textos = null;
        return Respuesta(d, null);
    });

    /// <summary>El texto solo puede usar las variables de su plantilla, y las obligatorias (el enlace de seguimiento, el código
    /// de la invitación…) no pueden faltar: sin ellas el mensaje no sirve.</summary>
    public static void Validar(DefinicionPlantilla d, string texto)
    {
        if (texto.Length is < 10 or > 1000)
            throw ReglaException.EnCampo("TEXTO_INVALIDO", "El mensaje debe tener entre 10 y 1000 caracteres.", "Texto");
        var usadas = Variable().Matches(texto).Select(m => m.Groups[1].Value).Distinct().ToList();
        var desconocidas = usadas.Where(v => !d.Variables.Contains(v)).ToList();
        if (desconocidas.Count > 0)
            throw ReglaException.EnCampo("VARIABLE_DESCONOCIDA",
                $"Este mensaje no conoce {string.Join(", ", desconocidas.Select(v => "{" + v + "}"))}. Puedes usar {string.Join(", ", d.Variables.Select(v => "{" + v + "}"))}.", "Texto");
        var faltan = d.Obligatorias.Where(v => !usadas.Contains(v)).ToList();
        if (faltan.Count > 0)
            throw ReglaException.EnCampo("VARIABLE_REQUERIDA",
                $"El mensaje necesita {string.Join(" y ", faltan.Select(v => "{" + v + "}"))}: sin eso el cliente no puede usarlo.", "Texto");
    }

    private static PlantillaRespuesta Respuesta(DefinicionPlantilla d, PlantillaMensaje? p)
    {
        var texto = p?.Texto ?? d.Defecto;
        // El {enlace} de muestra es el que lleva cada mensaje: el seguimiento, la página del producto o la de activar la cuenta.
        var muestra = new Dictionary<string, string>(Muestra);
        if (d.Clave == "PRODUCTO_VOLVIO")
            muestra["enlace"] = "https://tu-negocio.bo/p/costilla-de-cerdo";
        else if (d.Clave == "OFERTA_NUEVA")
            muestra["enlace"] = "https://tu-negocio.bo/p/costilla-de-cerdo";
        else if (d.Clave == "INVITACION_PORTAL")
            (muestra["enlace"], muestra["codigo"]) = ("https://tu-negocio.bo/Cuenta/Activar", "K7Q-4MZ");
        return new(d.Clave, d.Nombre, d.Uso, texto, d.Defecto, d.Variables, d.Obligatorias, p is not null, p?.ActualizadaEn, Aplicar(texto, muestra));
    }

    /// <summary>Identificador fijo de cada plantilla para la auditoría (las plantillas se identifican por su clave).</summary>
    public static Guid Id(string clave) => new(System.Security.Cryptography.MD5.HashData(System.Text.Encoding.UTF8.GetBytes("plantilla:" + clave)));

    public static string Dinero(decimal importe) => importe.ToString("N2", CultureInfo.GetCultureInfo("es-BO"));

    [GeneratedRegex(@"\{([A-Za-z]+)\}")]
    private static partial Regex Variable();
}
