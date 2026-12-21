using System.Security.Cryptography;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SGCP.Api.Comun;
using SGCP.Api.Contratos.Peticiones;
using SGCP.Api.Datos;
using SGCP.Api.Dominio.Entidades;
using SGCP.Api.Dominio.Enumeraciones;
using SGCP.Api.Seguridad;
namespace SGCP.Api.Servicios;

public record InvitacionCreada(Guid ClienteId, string Cliente, string Telefono, string Codigo, DateTime ExpiraEn);

/// <summary>
/// Portal para clientes que registró el personal. El cliente ya existe, pero no tiene usuario: la chanchería le entrega un
/// código de un solo uso (por WhatsApp o en persona) y el cliente termina su registro con el teléfono que tiene en su ficha,
/// ese código, su usuario, su correo y su contraseña. Sin el código no se puede: quien solo sepa el CI o el teléfono de otra
/// persona no puede ver sus pedidos ni sus deudas.
/// </summary>
public class ServicioPortalClientes(SgcpContext db, UnidadTrabajo unidad, ActorActual actor, ServicioAuditoria auditoria)
{
    public const int DiasVigencia = 7;
    public const int IntentosMaximos = 5;
    private const string Alfabeto = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789"; // sin 0/O ni 1/I, que se confunden al dictarlos
    private readonly PasswordHasher<Usuario> hasher = new();

    public Task<InvitacionCreada> Invitar(Guid clienteId) => unidad.Ejecutar(async () =>
    {
        var cliente = await db.Clientes.Vigentes().SingleOrDefaultAsync(x => x.Id == clienteId)
            ?? throw new ReglaException("NO_ENCONTRADO", "Cliente no encontrado.", 404);
        if (!cliente.Activo)
            throw new ReglaException("CLIENTE_INACTIVO", "Activa al cliente antes de invitarlo al portal.", 409);
        if (await CuentaActiva(clienteId) is { } login)
            throw new ReglaException("CLIENTE_CON_CUENTA", $"{cliente.Nombre} ya tiene su cuenta en el portal (usuario «{login}»). Si olvidó la contraseña, que use «¿Olvidaste tu contraseña?».", 409);
        if (Telefono(cliente.Telefono).Length < 7)
            throw ReglaException.EnCampo("TELEFONO_REQUERIDO", "Registra el teléfono del cliente: con él y el código activa su cuenta.", "Telefono", cliente.Telefono, 409);
        foreach (var anterior in await db.InvitacionesPortal.Where(x => x.ClienteId == clienteId && x.UsadaEn == null && !x.Anulada).ToListAsync())
            anterior.Anulada = true;
        var codigo = string.Concat(Enumerable.Range(0, 8).Select(_ => Alfabeto[RandomNumberGenerator.GetInt32(Alfabeto.Length)]));
        var invitacion = new InvitacionPortal
        {
            ClienteId = clienteId,
            CodigoHash = Huella(clienteId, codigo),
            CreadaEn = DateTime.UtcNow,
            ExpiraEn = DateTime.UtcNow.AddDays(DiasVigencia),
            CreadaPorId = actor.Id
        };
        db.InvitacionesPortal.Add(invitacion);
        auditoria.Registrar("INVITAR_PORTAL " + cliente.Nombre, "Cliente", clienteId);
        return new InvitacionCreada(clienteId, cliente.Nombre, cliente.Telefono, codigo[..4] + "-" + codigo[4..], invitacion.ExpiraEn);
    });

    /// <summary>El cliente termina su registro. Cualquier error responde lo mismo, para no revelar qué teléfonos son clientes.</summary>
    public async Task<Guid> Activar(ActivarClientePeticion p)
    {
        var resultado = await unidad.Ejecutar(async () =>
        {
            var telefono = Telefono(p.Telefono);
            var codigo = new string(p.Codigo.ToUpperInvariant().Where(char.IsLetterOrDigit).ToArray());
            var ahora = DateTime.UtcNow;
            var candidatas = await (from i in db.InvitacionesPortal
                                    join c in db.Clientes on i.ClienteId equals c.Id
                                    where i.UsadaEn == null && !i.Anulada && i.ExpiraEn > ahora && c.Activo && c.EliminadoEn == null
                                    select new { Invitacion = i, Cliente = c }).ToListAsync();
            var suya = candidatas.Where(x => telefono.Length >= 7 && Telefono(x.Cliente.Telefono) == telefono).ToList();
            var valida = suya.FirstOrDefault(x => CryptographicOperations.FixedTimeEquals(
                Convert.FromHexString(x.Invitacion.CodigoHash), Convert.FromHexString(Huella(x.Cliente.Id, codigo))));
            if (valida is null)
            {
                // Un intento fallido cuenta para las invitaciones de ese teléfono; a los 5 se anulan.
                foreach (var x in suya)
                    if (++x.Invitacion.IntentosFallidos >= IntentosMaximos)
                        x.Invitacion.Anulada = true;
                return (Guid?)null;
            }
            var cliente = valida.Cliente;
            if (await CuentaActiva(cliente.Id) is not null)
                throw new ReglaException("CLIENTE_CON_CUENTA", "Ya activaste tu cuenta. Inicia sesión o recupera tu contraseña.", 409);
            var login = p.Login.Trim().ToLowerInvariant();
            var correo = p.Correo.Trim().ToLowerInvariant();
            if (await db.Usuarios.AnyAsync(x => x.Login == login || x.Correo == correo))
                throw ReglaException.EnCampo("CUENTA_DUPLICADA", "Ese usuario o correo ya está registrado; elige otro.", "Login", p.Login, 409);
            var u = new Usuario
            {
                Nombre = cliente.Nombre,
                Login = login,
                Correo = correo,
                Telefono = cliente.Telefono,
                ClienteId = cliente.Id,
                CreadoEn = ahora,
                Roles = [await db.Roles.SingleAsync(x => x.Nombre == "COMPRADOR" && x.Activo)]
            };
            u.HashClave = hasher.HashPassword(u, p.Clave);
            db.Usuarios.Add(u);
            if (string.IsNullOrWhiteSpace(cliente.Correo))
                cliente.Correo = correo;
            if (p.RecibirOfertas && !cliente.RecibeOfertas)
                (cliente.RecibeOfertas, cliente.RecibeOfertasDesde) = (true, ahora);
            valida.Invitacion.UsadaEn = ahora;
            valida.Invitacion.UsuarioId = u.Id;
            auditoria.Registrar("ACTIVAR_CUENTA_CLIENTE " + login, "Cliente", cliente.Id, u.Id);
            return u.Id;
        });
        return resultado ?? throw new ReglaException("ACTIVACION_INVALIDA",
            "El teléfono o el código no coinciden, o el código venció. Pide uno nuevo en la chanchería.", 400);
    }

    public Task<string?> CuentaActiva(Guid clienteId) => db.Usuarios.AsNoTracking()
        .Where(x => x.ClienteId == clienteId && x.Estado == EstadoUsuario.ACTIVO).Select(x => x.Login).FirstOrDefaultAsync();

    /// <summary>Solo los dígitos, sin el 591 de Bolivia: «+591 700-11111» y «70011111» son el mismo teléfono.</summary>
    public static string Telefono(string? texto)
    {
        var digitos = new string((texto ?? "").Where(char.IsDigit).ToArray());
        return digitos.Length > 8 && digitos.StartsWith("591") ? digitos[3..] : digitos;
    }

    private static string Huella(Guid clienteId, string codigo) => ServicioAutenticacion.Hash(clienteId.ToString("N") + ":" + codigo);
}
