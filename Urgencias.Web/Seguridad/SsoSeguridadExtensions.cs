using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;

namespace Urgencias.Web.Seguridad;

/// <summary>Datos del registro de Urgencias en Seguridad (client_id "urg-web", tipo CONFIDENCIAL).</summary>
public sealed class OpcionesSso
{
    public const string Seccion = "Seguridad";

    /// <summary>URL de Seguridad, p. ej. http://IP-de-SEG:5089 (se comparte por el canal del equipo).</summary>
    public string? Url { get; set; }

    public string? ClientId { get; set; }

    /// <summary>Secreto entregado por enlace de un solo uso. Solo en el .env, nunca en el repositorio.</summary>
    public string? ClientSecret { get; set; }

    /// <summary>La red de pruebas de Seguridad es HTTP; cuando tengan HTTPS se pone en true.</summary>
    public bool RequireHttpsMetadata { get; set; }

    public bool Habilitado =>
        !string.IsNullOrWhiteSpace(Url) && !string.IsNullOrWhiteSpace(ClientId) && !string.IsNullOrWhiteSpace(ClientSecret);
}

/// <summary>
/// Inicio de sesión único con Seguridad Informática (contrato SEG v1.3, sección 11):
/// OpenID Connect Authorization Code + PKCE (S256), modelo BFF: los tokens se quedan en el servidor
/// y el navegador solo recibe la cookie HttpOnly de Urgencias.
/// - Solo se activa si Seguridad__Url, Seguridad__ClientId y Seguridad__ClientSecret están en el .env;
///   si falta alguno, el esquema existe pero vacío y el login no ofrece el botón.
/// - La identidad sale del access_token (trae rol, modulo y personalUuid) validado igual que en la API;
///   sin rol de Urgencias o con rol de administrador, no entra.
/// </summary>
public static class SsoSeguridadExtensions
{
    public const string EsquemaSso = "SeguridadSso";

    public static IServiceCollection AgregarSsoSeguridad(this IServiceCollection services, IConfiguration configuration)
    {
        // Se lee al usarse (IOptions), no al arrancar: así toma el .env y la configuración de las pruebas.
        services.Configure<OpcionesSso>(configuration.GetSection(OpcionesSso.Seccion));

        services.AddAuthentication().AddOpenIdConnect(EsquemaSso, "Seguridad Informática", _ => { });

        services.AddOptions<OpenIdConnectOptions>(EsquemaSso)
            .Configure<IOptions<OpcionesSso>>((options, opcionesSso) =>
            {
                var sso = opcionesSso.Value;

                options.ResponseType = OpenIdConnectResponseType.Code;
                options.ResponseMode = OpenIdConnectResponseMode.Query;
                options.UsePkce = true;
                options.Scope.Clear();
                options.Scope.Add("openid");
                options.CallbackPath = "/signin-oidc";
                options.SignedOutCallbackPath = "/signout-callback-oidc";
                options.SignedOutRedirectUri = "/Login";
                options.SaveTokens = true;
                options.MapInboundClaims = false;
                options.GetClaimsFromUserInfoEndpoint = false; // SEG no tiene userinfo
                options.SignInScheme = FrontSeguridadExtensions.EsquemaFront;
                options.TokenValidationParameters.NameClaimType = "preferred_username";

                // En HTTP, SameSite=None se rechaza; como SEG responde por query (GET), Lax basta.
                options.CorrelationCookie.SameSite = SameSiteMode.Lax;
                options.CorrelationCookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
                options.NonceCookie.SameSite = SameSiteMode.Lax;
                options.NonceCookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;

                if (sso.Habilitado)
                {
                    options.Authority = sso.Url!.TrimEnd('/');
                    options.RequireHttpsMetadata = sso.RequireHttpsMetadata;
                    options.ClientId = sso.ClientId;
                    options.ClientSecret = sso.ClientSecret;
                }
                else
                {
                    // SSO apagado: configuración vacía para que el esquema exista sin consultar a nadie.
                    // El login no ofrece el botón y el handler Sso responde 404.
                    options.ClientId = "sso-deshabilitado";
                    options.Configuration = new OpenIdConnectConfiguration();
                }

                options.Events = new OpenIdConnectEvents
                {
                    OnTokenValidated = ConstruirSesionDesdeAccessTokenAsync,
                    OnRemoteFailure = contexto =>
                    {
                        // access_denied (sin rol en URG), login_required, invalid_grant…: de vuelta al login con aviso.
                        var codigo = contexto.Failure?.Message.Contains("access_denied", StringComparison.OrdinalIgnoreCase) == true
                            ? "sin_acceso"
                            : "sso_fallo";
                        contexto.Response.Redirect($"/Login?error={codigo}");
                        contexto.HandleResponse();
                        return Task.CompletedTask;
                    }
                };
            });

        return services;
    }

    /// <summary>
    /// Reemplaza la identidad del id_token por la del access_token (el que trae rol y personalUuid),
    /// validado con los mismos parámetros que la API. Conserva el nombre de usuario del id_token.
    /// </summary>
    private static async Task ConstruirSesionDesdeAccessTokenAsync(TokenValidatedContext contexto)
    {
        var accessToken = contexto.TokenEndpointResponse?.AccessToken;
        var validador = contexto.HttpContext.RequestServices.GetRequiredService<ValidadorTokenFront>();
        var resultado = await validador.ValidarAsync(accessToken);

        if (!resultado.Exito)
        {
            contexto.Response.Redirect("/Login?error=sin_acceso");
            contexto.HandleResponse();
            return;
        }

        var claims = resultado.Principal!.Claims.ToList();
        var usuario = contexto.Principal?.FindFirst("preferred_username")?.Value;
        if (!string.IsNullOrWhiteSpace(usuario) && !claims.Exists(c => c.Type == "nombre"))
        {
            claims.Add(new Claim("nombre", usuario));
        }

        contexto.Principal = new ClaimsPrincipal(
            new ClaimsIdentity(claims, FrontSeguridadExtensions.EsquemaFront, "sub", "rol"));

        // La sesión dura lo mismo que el access_token (60 min, SEG no da refresh_token).
        if (resultado.Expira is { } expira)
        {
            contexto.Properties!.ExpiresUtc = expira;
            contexto.Properties.IsPersistent = false;
            contexto.Properties.AllowRefresh = false;
        }
    }
}
