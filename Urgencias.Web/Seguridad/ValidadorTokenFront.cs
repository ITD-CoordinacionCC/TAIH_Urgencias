using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;

namespace Urgencias.Web.Seguridad;

/// <summary>
/// Valida el JWT que pega el usuario en el Login con EXACTAMENTE los mismos parámetros que la API
/// (emisor, audiencia, firma y vigencia) y lo convierte en la identidad de la cookie del front.
/// Lo usan el login con token y el SSO (el access_token que regresa Seguridad).
/// </summary>
public sealed class ValidadorTokenFront
{
    private const int LongitudMaximaToken = 8192;

    private readonly IOptionsMonitor<JwtBearerOptions> _opcionesJwt;

    public ValidadorTokenFront(IOptionsMonitor<JwtBearerOptions> opcionesJwt)
    {
        _opcionesJwt = opcionesJwt;
    }

    public async Task<ResultadoValidacionToken> ValidarAsync(string? token)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Length > LongitudMaximaToken)
        {
            return ResultadoValidacionToken.Error("Pega el token completo que te dio Seguridad Informática.");
        }

        var opciones = _opcionesJwt.Get(JwtBearerDefaults.AuthenticationScheme);
        var parametros = opciones.TokenValidationParameters.Clone();

        // RS256 (Seguridad v1.3): con Jwt__Authority las llaves públicas vienen del JWKS de Seguridad,
        // igual que en la API. Se guardan en caché y solo se vuelven a pedir si llega un "kid" nuevo.
        if (opciones.ConfigurationManager is not null)
        {
            try
            {
                var configuracion = await opciones.ConfigurationManager.GetConfigurationAsync(CancellationToken.None);
                parametros.IssuerSigningKeys = configuracion.SigningKeys;
            }
            catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException or IOException)
            {
                return ResultadoValidacionToken.Error("No se pudo consultar a Seguridad Informática para validar el token. Intenta en unos segundos.");
            }
        }

        var handler = new JsonWebTokenHandler { MapInboundClaims = false };

        var resultado = await handler.ValidateTokenAsync(token.Trim(), parametros);
        if (!resultado.IsValid || resultado.ClaimsIdentity is null)
        {
            return ResultadoValidacionToken.Error(
                "El token no es válido o ya expiró.");
        }

        var identidad = new ClaimsIdentity(resultado.ClaimsIdentity.Claims, FrontSeguridadExtensions.EsquemaFront, "sub", "rol");
        var principal = new ClaimsPrincipal(identidad);

        if (!PoliticasSeguridad.TieneAccesoPermitidoEnUrgencias(principal))
        {
            return ResultadoValidacionToken.Error("Tu rol no tiene acceso al módulo de Urgencias.");
        }

        DateTimeOffset? expira = resultado.SecurityToken is JsonWebToken jwt
            ? new DateTimeOffset(DateTime.SpecifyKind(jwt.ValidTo, DateTimeKind.Utc))
            : null;

        return new ResultadoValidacionToken(principal, expira, null);
    }
}

public sealed record ResultadoValidacionToken(ClaimsPrincipal? Principal, DateTimeOffset? Expira, string? MensajeError)
{
    public bool Exito => Principal is not null;

    public static ResultadoValidacionToken Error(string mensaje) => new(null, null, mensaje);
}
