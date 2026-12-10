using System.Net;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Urgencias.Domain.Constantes;
using Urgencias.Web.Comun;

namespace Urgencias.Web.Seguridad;

public static class SeguridadApiExtensions
{
    private static readonly JsonSerializerOptions JsonOpciones = new(JsonSerializerDefaults.Web);

    /// <summary>
    /// Registra autenticación JWT común (CONTRATO-HOSPITAL.md: HS256, iss=hospital-seguridad,
    /// aud=hospital-api, MapInboundClaims=false, RoleClaimType="rol"), políticas por rol,
    /// bloqueo de Administrador, rate limiting, timeouts y encabezados de proxy nginx.
    /// </summary>
    public static IServiceCollection AgregarSeguridadApi(
        this IServiceCollection services,
        IConfiguration configuration,
        IHostEnvironment environment)
    {
        services.Configure<OpcionesJwt>(configuration.GetSection(OpcionesJwt.Seccion));
        services.Configure<OpcionesSeguridadApi>(configuration.GetSection(OpcionesSeguridadApi.Seccion));

        // Soporte para 3 réplicas detrás de nginx (IP real del cliente y esquema)
        services.Configure<ForwardedHeadersOptions>(options =>
        {
            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            options.KnownIPNetworks.Clear();
            options.KnownProxies.Clear();
        });

        // 1. Autenticación JWT Bearer conforme a CONTRATO-HOSPITAL.md
        services
            .AddAuthentication(options =>
            {
                options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
                options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
            })
            .AddJwtBearer();

        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IOptions<OpcionesJwt>, IHostEnvironment>((options, opcionesJwtWrapper, env) =>
            {
                var opcionesJwt = opcionesJwtWrapper.Value;

                // Obligatorio por CONTRATO-HOSPITAL.md: conserva claims exactos ("rol", "sub", "personalUuid", "modulo").
                options.MapInboundClaims = false;
                options.RequireHttpsMetadata = !env.IsDevelopment() && opcionesJwt.RequireHttpsMetadata;

                if (!string.IsNullOrWhiteSpace(opcionesJwt.Authority))
                {
                    options.Authority = opcionesJwt.Authority;
                }

                var signingKey = !string.IsNullOrWhiteSpace(opcionesJwt.SigningKey)
                    ? new SymmetricSecurityKey(Encoding.UTF8.GetBytes(opcionesJwt.SigningKey))
                    : null;

                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = opcionesJwt.Issuer,
                    ValidateAudience = true,
                    ValidAudience = opcionesJwt.Audience,
                    ValidateLifetime = true,
                    RequireExpirationTime = true,
                    ClockSkew = TimeSpan.FromSeconds(30),
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = signingKey,
                    RoleClaimType = "rol",
                    NameClaimType = "sub"
                };

                options.Events = new JwtBearerEvents
                {
                    OnChallenge = async context =>
                    {
                        if (!context.Request.Path.StartsWithSegments("/api"))
                        {
                            return;
                        }

                        context.HandleResponse();
                        context.Response.StatusCode = (int)HttpStatusCode.Unauthorized;
                        context.Response.ContentType = "application/json";

                        var respuesta = RespuestaErrorContrato.Unico(
                            "NO_AUTENTICADO",
                            "Se requiere un token Bearer válido emitido por hospital-seguridad.");

                        await context.Response.WriteAsync(JsonSerializer.Serialize(respuesta, JsonOpciones));
                    },
                    OnForbidden = async context =>
                    {
                        if (!context.Request.Path.StartsWithSegments("/api"))
                        {
                            return;
                        }

                        context.Response.StatusCode = (int)HttpStatusCode.Forbidden;
                        context.Response.ContentType = "application/json";

                        var respuesta = RespuestaErrorContrato.Unico(
                            "ACCESO_DENEGADO",
                            "Su rol o módulo no está autorizado para acceder a este recurso de Urgencias.");

                        await context.Response.WriteAsync(JsonSerializer.Serialize(respuesta, JsonOpciones));
                    }
                };
            });

        // 2. Autorización por rol con rechazo por defecto y bloqueo explícito de Administrador
        services.AddAuthorization(options =>
        {
            options.AddPolicy(PoliticasSeguridad.AccesoApiUrgencias, policy =>
            {
                policy.AddAuthenticationSchemes(JwtBearerDefaults.AuthenticationScheme);
                policy.RequireAuthenticatedUser();
                policy.RequireAssertion(ctx => PoliticasSeguridad.TieneAccesoPermitidoEnUrgencias(ctx.User));
            });

            options.AddPolicy(PoliticasSeguridad.SoloRecepcionista, policy =>
            {
                policy.AddAuthenticationSchemes(JwtBearerDefaults.AuthenticationScheme);
                policy.RequireAssertion(ctx =>
                    PoliticasSeguridad.TieneAlgunRolPermitido(ctx.User, RolesUrgencias.Recepcionista, RolesUrgencias.Servicio));
            });

            options.AddPolicy(PoliticasSeguridad.SoloEnfermeria, policy =>
            {
                policy.AddAuthenticationSchemes(JwtBearerDefaults.AuthenticationScheme);
                policy.RequireAssertion(ctx =>
                    PoliticasSeguridad.TieneAlgunRolPermitido(ctx.User, RolesUrgencias.Enfermeria));
            });

            options.AddPolicy(PoliticasSeguridad.SoloMedico, policy =>
            {
                policy.AddAuthenticationSchemes(JwtBearerDefaults.AuthenticationScheme);
                policy.RequireAssertion(ctx =>
                    PoliticasSeguridad.TieneAlgunRolPermitido(ctx.User, RolesUrgencias.Medico));
            });

            options.AddPolicy(PoliticasSeguridad.PersonalClinico, policy =>
            {
                policy.AddAuthenticationSchemes(JwtBearerDefaults.AuthenticationScheme);
                policy.RequireAssertion(ctx =>
                    PoliticasSeguridad.TieneAlgunRolPermitido(ctx.User, RolesUrgencias.Enfermeria, RolesUrgencias.Medico));
            });

            // CU30: POST /api/externa/v1/referencias solo acepta tokens de módulo CE con rol SERVICIO
            options.AddPolicy(PoliticasSeguridad.ConsultaExternaServicio, policy =>
            {
                policy.AddAuthenticationSchemes(JwtBearerDefaults.AuthenticationScheme);
                policy.RequireAssertion(ctx => PoliticasSeguridad.EsServicioDeConsultaExterna(ctx.User));
            });

            // CU30: GET /api/externa/v1/referencias/{folio} acepta CE (SERVICIO) o personal interno de Urgencias
            options.AddPolicy(PoliticasSeguridad.ConsultaReferenciaExterna, policy =>
            {
                policy.AddAuthenticationSchemes(JwtBearerDefaults.AuthenticationScheme);
                policy.RequireAssertion(ctx =>
                    PoliticasSeguridad.EsServicioDeConsultaExterna(ctx.User) ||
                    PoliticasSeguridad.TieneAlgunRolPermitido(
                        ctx.User,
                        RolesUrgencias.Recepcionista,
                        RolesUrgencias.Enfermeria,
                        RolesUrgencias.Medico));
            });
        });

        // 3. Rate Limiting particionado por usuario autenticado o IP cliente
        services.AddRateLimiter(_ => { });
        services.AddOptions<RateLimiterOptions>()
            .Configure<IOptions<OpcionesSeguridadApi>>((options, seguridadWrapper) =>
            {
                var rl = seguridadWrapper.Value.RateLimiting;
                var permitLimit = Math.Max(1, rl.PermitLimit);
                var windowSeconds = Math.Max(1, rl.WindowSeconds);
                var queueLimit = Math.Max(0, rl.QueueLimit);

                options.RejectionStatusCode = (int)HttpStatusCode.TooManyRequests;

                options.OnRejected = async (context, cancellationToken) =>
                {
                    if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
                    {
                        context.HttpContext.Response.Headers.RetryAfter =
                            Math.Ceiling(retryAfter.TotalSeconds).ToString();
                    }

                    context.HttpContext.Response.ContentType = "application/json";

                    var respuesta = RespuestaErrorContrato.Unico(
                        "LIMITE_PETICIONES_EXCEDIDO",
                        "Se excedió el límite de peticiones permitido. Intente nuevamente en unos segundos.");

                    await context.HttpContext.Response.WriteAsync(
                        JsonSerializer.Serialize(respuesta, JsonOpciones),
                        cancellationToken);
                };

                options.AddPolicy(PoliticasSeguridad.RateLimitApiGeneral, httpContext =>
                {
                    var particion = httpContext.User.FindFirst("sub")?.Value
                        ?? httpContext.User.FindFirstValue(ClaimTypes.NameIdentifier)
                        ?? httpContext.Connection.RemoteIpAddress?.ToString()
                        ?? "ip-desconocida";

                    return RateLimitPartition.GetFixedWindowLimiter(
                        particion,
                        _ => new FixedWindowRateLimiterOptions
                        {
                            PermitLimit = permitLimit,
                            Window = TimeSpan.FromSeconds(windowSeconds),
                            QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                            QueueLimit = queueLimit,
                            AutoReplenishment = true
                        });
                });
            });

        // 4. Timeouts máximos de petición HTTP
        services.AddRequestTimeouts();
        services.AddOptions<Microsoft.AspNetCore.Http.Timeouts.RequestTimeoutOptions>()
            .Configure<IOptions<OpcionesSeguridadApi>>((options, seguridadWrapper) =>
            {
                var timeoutSegundos = Math.Clamp(seguridadWrapper.Value.TimeoutPeticionSegundos, 1, 60);
                options.DefaultPolicy = new Microsoft.AspNetCore.Http.Timeouts.RequestTimeoutPolicy
                {
                    Timeout = TimeSpan.FromSeconds(timeoutSegundos),
                    TimeoutStatusCode = (int)HttpStatusCode.GatewayTimeout
                };
            });

        return services;
    }
}
