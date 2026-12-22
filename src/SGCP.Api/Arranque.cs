using System.Security.Claims;
using System.Text;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;
using SGCP.Api.Comun;
using SGCP.Api.Contratos.Respuestas;
using SGCP.Api.Datos;
using SGCP.Api.Dominio.Enumeraciones;
using SGCP.Api.Seguridad;
using SGCP.Api.Servicios;
namespace SGCP.Api;

public static class Arranque
{
    public static WebApplication Crear(string[] args, Action<WebApplicationBuilder>? personalizar = null)
    {
        var b = WebApplication.CreateBuilder(new WebApplicationOptions { Args = args, ApplicationName = typeof(Arranque).Assembly.FullName });
        b.Configuration.AddJsonFile("appsettings.Local.json", optional: true).AddEnvironmentVariables();
        // 30-11-2026 · Para publicar la API detrás de un proxy inverso (la versión en línea).
        // Sin esto, RemoteIpAddress es siempre la IP del proxy: el tope de 40 intentos por minuto
        // de /auth (política "acceso") sería uno solo para todos los visitantes, y UseHttpsRedirection
        // vería cada pedido como http y lo redirigiría en bucle. Solo se confía en redes privadas,
        // que es donde vive el proxy; una cabecera X-Forwarded-For que llega de afuera se ignora.
        b.Services.Configure<ForwardedHeadersOptions>(o =>
        {
            o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            o.KnownProxies.Clear();
            o.KnownIPNetworks.Clear();
            o.KnownIPNetworks.Add(System.Net.IPNetwork.Parse("10.0.0.0/8"));
            o.KnownIPNetworks.Add(System.Net.IPNetwork.Parse("172.16.0.0/12"));
            o.KnownIPNetworks.Add(System.Net.IPNetwork.Parse("192.168.0.0/16"));
        });
        // 30-11-2026 · No anunciar el servidor web en cada respuesta (cabecera Server).
        b.WebHost.ConfigureKestrel(o => o.AddServerHeader = false);
        ConfiguracionBaseDatos.AgregarContexto(b.Services, b.Configuration);
        b.Services.AddHttpContextAccessor();
        b.Services.AddScoped<ActorActual>();
        b.Services.AddScoped<GeneradorToken>();
        b.Services.AddScoped<UnidadTrabajo>();
        b.Services.AddScoped<ServicioAuditoria>();
        b.Services.AddScoped<ServicioCambiosCatalogo>();
        b.Services.AddScoped<ServicioEliminacion>();
        b.Services.AddScoped<ServicioPapelera>();
        b.Services.AddScoped<ServicioAutenticacion>();
        b.Services.AddScoped<EntregaRecuperacion>();
        b.Services.AddScoped<ServicioUsuarios>();
        b.Services.AddScoped<ServicioClientes>();
        b.Services.AddScoped<ServicioCatalogo>();
        b.Services.AddScoped<ServicioStockBajo>();
        b.Services.AddScoped<ServicioFotos>();
        b.Services.AddScoped<ServicioPromociones>();
        b.Services.AddScoped<ServicioAtencionClientes>();
        b.Services.AddScoped<ServicioPlantillas>();
        b.Services.AddScoped<ServicioMensajes>();
        b.Services.AddScoped<ServicioNegocio>().AddScoped<ServicioCuenta>();
        b.Services.AddScoped<ServicioPrecios>();
        b.Services.AddScoped<GeneradorCodigo>();
        b.Services.AddScoped<ServicioCotizaciones>();
        b.Services.AddScoped<ServicioConfirmarPedido>();
        b.Services.AddScoped<ServicioProduccion>();
        b.Services.AddScoped<ServicioFinanzas>();
        b.Services.AddScoped<ServicioEstadoCuenta>();
        b.Services.AddScoped<ServicioTablero>();
        b.Services.AddScoped<IAlertasCamarasTablero, AlertasCamarasTablero>();
        b.Services.AddSingleton(TimeProvider.System);
        b.Services.AddScoped<SGCP.Api.Patrones.Reportes.ReportesFacade>();
        b.Services.AddSingleton<ExportadorReportes>();
        b.Services.AddScoped<ServicioFiscal>();
        b.Services.AddScoped<SGCP.Api.Patrones.Fiscal.IProveedorFiscal, SGCP.Api.Patrones.Fiscal.ProveedorFiscalNoConfiguradoAdapter>();
        b.Services.AddScoped<ServicioEntregas>();
        b.Services.AddScoped<SGCP.Api.Patrones.Comercial.SelectorCondicion>();
        b.Services.AddScoped<SGCP.Api.Patrones.Comercial.IEstrategiaCondicion, SGCP.Api.Patrones.Comercial.CondicionContado>();
        b.Services.AddScoped<SGCP.Api.Patrones.Comercial.IEstrategiaCondicion, SGCP.Api.Patrones.Comercial.CondicionCredito>();
        b.Services.AddScoped<ServicioInventario>();
        b.Services.AddScoped<ServicioFidelidad>();
        b.Services.AddScoped<ServicioNotasVenta>();
        b.Services.AddScoped<ServicioPortalClientes>();
        b.Services.AddScoped<ServicioVentaRapida>();
        b.Services.AddScoped<ServicioCamaras>();
        b.Services.AddScoped<SGCP.Api.Patrones.Produccion.SelectorFabrica>();
        b.Services.AddScoped<SGCP.Api.Patrones.Produccion.FabricaResultado, SGCP.Api.Patrones.Produccion.FabricaFaeneo>();
        b.Services.AddScoped<SGCP.Api.Patrones.Produccion.FabricaResultado, SGCP.Api.Patrones.Produccion.FabricaDerivado>();
        b.Services.AddControllers(o => o.SuppressImplicitRequiredAttributeForNonNullableReferenceTypes = true)
            .AddApplicationPart(typeof(Arranque).Assembly)
            .AddJsonOptions(o => { o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: false)); o.JsonSerializerOptions.ReferenceHandler = ReferenceHandler.IgnoreCycles; o.JsonSerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull; });
        b.Services.Configure<ApiBehaviorOptions>(o => o.InvalidModelStateResponseFactory = c =>
        {
            var detalles = c.ModelState.Where(x => x.Value?.Errors.Count > 0)
                .Select(x => new DetalleError(DetalleError.NormalizarCampo(x.Key),
                    DetalleError.ValorSeguro(x.Key, x.Value!.AttemptedValue),
                    string.Join(" ", x.Value.Errors.Select(e => DetalleError.Traducir(x.Key, e.ErrorMessage)).Distinct())))
                .ToArray();
            var campos = detalles.Select(x => DetalleError.Etiqueta(x.Campo)).Distinct().ToArray();
            // Sprint 6: con un solo campo, el mensaje dice qué pasa con él (antes: «Revisa 1 campo: Detalles.»).
            return new BadRequestObjectResult(new ErrorRespuesta("DATOS_INVALIDOS",
                detalles.Length == 1 ? detalles[0].Motivo :
                $"Revisa {campos.Length} {(campos.Length == 1 ? "campo" : "campos")}: {string.Join(", ", campos)}.",
                detalles.Cast<object>().ToArray()));
        });
        personalizar?.Invoke(b);
        var clave = b.Configuration["Jwt:Clave"];
        if (string.IsNullOrWhiteSpace(clave) || Encoding.UTF8.GetByteCount(clave) < 32)
            throw new InvalidOperationException("Configura Jwt:Clave mediante user-secrets o variable de entorno (mínimo 32 bytes).");
        b.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(o =>
        {
            o.MapInboundClaims = false;
            o.TokenValidationParameters = new()
            {
                ValidateIssuer = true,
                ValidIssuer = b.Configuration["Jwt:Emisor"] ?? "SGCPapi",
                ValidateAudience = true,
                ValidAudience = b.Configuration["Jwt:Audiencia"] ?? "SGCPclientes",
                ValidateIssuerSigningKey = true,
                IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(clave)),
                ValidateLifetime = true,
                ClockSkew = TimeSpan.FromSeconds(10),
                NameClaimType = "name",
                RoleClaimType = "rol"
            };
            o.Events = new JwtBearerEvents
            {
                OnTokenValidated = async c =>
                {
                    if (!Guid.TryParse(c.Principal?.FindFirstValue("sid"),
                            out var sid) || !Guid.TryParse(c.Principal?.FindFirstValue("sub"),
                            out var uid))
                    {
                        c.Fail("Sesión inválida");
                        return;
                    }
                    var db = c.HttpContext.RequestServices.GetRequiredService<SgcpContext>();
                    var sesion = await db.Sesiones.AsNoTracking()
                        .Include(x => x.Usuario)
                        .ThenInclude(x => x.Roles)
                        .ThenInclude(x => x.Permisos)
                        .SingleOrDefaultAsync(x => x.Id == sid && x.UsuarioId == uid);
                    if (sesion is null
                        || sesion.Revocada
                        || sesion.Expira <= DateTime.UtcNow
                        || sesion.Usuario.Estado != EstadoUsuario.ACTIVO)
                    {
                        c.Fail("Sesión vencida o revocada");
                        return;
                    }
                    c.Principal = new ClaimsPrincipal(new ClaimsIdentity(GeneradorToken.Claims(sesion.Usuario, sid),
                            "Bearer",
                            "name",
                            "rol"));
                },
                OnChallenge = async c =>
                {
                    c.HandleResponse();
                    c.Response.StatusCode = 401;
                    await c.Response.WriteAsJsonAsync(new ErrorRespuesta("SESION_REQUERIDA",
                        "Inicia sesión nuevamente.",
                        []));
                },
                OnForbidden = async c =>
                {
                    c.Response.StatusCode = 403;
                    await c.Response.WriteAsJsonAsync(new ErrorRespuesta("SIN_PERMISO",
                        "No tienes permiso para esta operación.",
                        []));
                }
            };
        });
        b.Services.AddAuthorization(o => { foreach (var permiso in Permisos.Todos) o.AddPolicy(permiso, p => p.RequireAuthenticatedUser().RequireClaim("permiso", permiso));
            o.AddPolicy("rutas.finalizar", p => p.RequireAuthenticatedUser().RequireClaim("permiso", "entregas.administrar", "entregas.repartir"));
            o.AddPolicy("stock.minimo", p => p.RequireAuthenticatedUser().RequireClaim("permiso", "catalogo.administrar", "inventario.administrar")); });
        b.Services.AddRateLimiter(o =>
        {
            o.RejectionStatusCode = 429;
            o.AddPolicy("acceso", c => RateLimitPartition.GetFixedWindowLimiter(c.Connection.RemoteIpAddress?.ToString() ?? "local", _ => new()
            {
                PermitLimit = 40,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            }));
            // Sprint 6 · Página pública de seguimiento: más holgada que el acceso (la abren muchos clientes, a veces desde la web,
            // que llega con una sola IP). El código tiene 32^10 combinaciones: adivinarlo a este ritmo no es posible.
            o.AddPolicy("seguimiento", c => RateLimitPartition.GetFixedWindowLimiter(c.Connection.RemoteIpAddress?.ToString() ?? "local", _ => new()
            {
                PermitLimit = 300,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            }));
        });
        b.Services.AddEndpointsApiExplorer();
        b.Services.AddSwaggerGen(o =>
        {
            var archivoXml = $"{typeof(Arranque).Assembly.GetName().Name}.xml";
            o.IncludeXmlComments(Path.Combine(AppContext.BaseDirectory, archivoXml));
            o.SwaggerDoc("v1",
                new()
                {
                    Title = "SGCP · Sistema de Gestión Comercial Porcino",
                    Version = "v1",
                    Description = "API para gestionar clientes, catálogo, cotizaciones, pedidos, producción, inventario, cobranza y entregas. Usa un token JWT para acceder a las operaciones protegidas.",
                    Contact = new OpenApiContact
                    {
                        Name = "Equipo SGCP",
                        Url = new Uri("https://github.com/Sistema-de-Gestion-Comercial-Porcino/SGCPapi")
                    }
                });
            o.AddSecurityDefinition("Bearer",
                new OpenApiSecurityScheme
                {
                    Type = SecuritySchemeType.Http,
                    Scheme = "bearer",
                    BearerFormat = "JWT"
                });
            o.AddSecurityRequirement(doc => new OpenApiSecurityRequirement { [new OpenApiSecuritySchemeReference("Bearer", doc)] = [] });
        });
        var app = b.Build();
        // 30-11-2026 · Primero de todo: los demás (errores, HTTPS, límite por IP) ya ven la IP y el esquema reales.
        app.UseForwardedHeaders();
        app.UseMiddleware<ErroresMiddleware>();
        if (app.Environment.IsDevelopment() || app.Environment.IsEnvironment("Testing"))
        {
            app.UseSwagger();
            app.UseSwaggerUI();
        }
        else
        {
            app.UseHsts();
            app.UseHttpsRedirection();
        }
        app.UseRateLimiter();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapControllers();
        // 30-11-2026 · La salud también bajo /api/v1: detrás del proxy de la versión en línea solo /api/
        // llega a la API (lo demás va a la web), y el despliegue la comprueba por ahí. "Slug" sale de
        // Sitio:Slug y permite detectar si el proxy mandó este sitio a la API de otro.
        var salud = () => Results.Ok(new { Servicio = "SGCPapi", Estado = "Disponible", Slug = app.Configuration["Sitio:Slug"] ?? "" });
        app.MapGet("/salud", salud).AllowAnonymous();
        app.MapGet("/api/v1/salud", salud).AllowAnonymous();
        return app;
    }
    public static async Task Inicializar(WebApplication app)
    {
        if (app.Configuration.GetValue<bool>("DatosIniciales:Habilitar"))
        {
            await using var scope = app.Services.CreateAsyncScope();
            await DatosIniciales.Sembrar(scope.ServiceProvider.GetRequiredService<SgcpContext>(), app.Configuration);
        }
    }
}
