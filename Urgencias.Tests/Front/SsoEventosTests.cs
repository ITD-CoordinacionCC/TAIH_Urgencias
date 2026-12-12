using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;
using NSubstitute;
using Urgencias.Domain.Constantes;
using Urgencias.Web.Seguridad;
using Xunit;
using TokenValidatedContext = Microsoft.AspNetCore.Authentication.OpenIdConnect.TokenValidatedContext;

namespace Urgencias.Tests.Front;

/// <summary>
/// SSO con Seguridad (Persona C): configuración del esquema OIDC y lo que pasa al volver de Seguridad
/// (acceso negado, fallo, y construcción de la sesión a partir del access_token).
/// </summary>
public sealed class SsoEventosTests
{
    private const string Emisor = "hospital-seguridad";
    private const string Audiencia = "hospital-api";
    private static readonly SymmetricSecurityKey Llave = new(Enumerable.Range(10, 48).Select(i => (byte)i).ToArray());

    private static OpenIdConnectOptions OpcionesOidc(bool habilitado)
    {
        var valores = new Dictionary<string, string?>();
        if (habilitado)
        {
            valores["Seguridad:Url"] = "http://seguridad:5000/";
            valores["Seguridad:ClientId"] = "urg-web";
            valores["Seguridad:ClientSecret"] = "secreto-de-prueba";
        }

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDataProtection();
        services.AddAuthentication();
        services.AgregarSsoSeguridad(new ConfigurationBuilder().AddInMemoryCollection(valores).Build());

        return services.BuildServiceProvider()
            .GetRequiredService<IOptionsMonitor<OpenIdConnectOptions>>()
            .Get(SsoSeguridadExtensions.EsquemaSso);
    }

    private static AuthenticationScheme Esquema() =>
        new(SsoSeguridadExtensions.EsquemaSso, null, typeof(OpenIdConnectHandler));

    [Fact]
    public void Habilitado_ApuntaASeguridadConCodePkceYQuery()
    {
        var o = OpcionesOidc(habilitado: true);

        Assert.Equal("http://seguridad:5000", o.Authority);
        Assert.Equal("urg-web", o.ClientId);
        Assert.True(o.UsePkce);
        Assert.Equal(OpenIdConnectResponseType.Code, o.ResponseType);
        Assert.Equal(OpenIdConnectResponseMode.Query, o.ResponseMode);
        Assert.True(o.SaveTokens);
        Assert.Equal(FrontSeguridadExtensions.EsquemaFront, o.SignInScheme);
    }

    [Fact]
    public void Deshabilitado_ExisteSinConsultarANadie()
    {
        var o = OpcionesOidc(habilitado: false);

        Assert.Equal("sso-deshabilitado", o.ClientId);
        Assert.NotNull(o.Configuration);
    }

    [Theory]
    [InlineData("access_denied: el usuario no tiene rol", "/Login?error=sin_acceso")]
    [InlineData("invalid_grant", "/Login?error=sso_fallo")]
    [InlineData(null, "/Login?error=sso_fallo")]
    public async Task FalloRemoto_RegresaAlLoginConAviso(string? mensaje, string destino)
    {
        var o = OpcionesOidc(habilitado: true);
        var http = new DefaultHttpContext();
        var contexto = new RemoteFailureContext(http, Esquema(), o, mensaje is null ? null! : new InvalidOperationException(mensaje));

        await o.Events.RemoteFailure(contexto);

        Assert.Equal(destino, http.Response.Headers.Location.ToString());
        Assert.True(contexto.Result?.Handled);
    }

    // ---- Construcción de la sesión desde el access_token ----

    private static string Token(string rol, bool conNombre = false)
    {
        var claims = new List<Claim> { new("sub", "usr-sso"), new("rol", rol) };
        if (conNombre)
        {
            claims.Add(new Claim("nombre", "Dra. Desde Token"));
        }

        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = Emisor,
            Audience = Audiencia,
            Subject = new ClaimsIdentity(claims),
            Expires = DateTime.UtcNow.AddMinutes(60),
            SigningCredentials = new SigningCredentials(Llave, SecurityAlgorithms.HmacSha256)
        });
    }

    private static async Task<(TokenValidatedContext Contexto, HttpContext Http)> Validar(string? accessToken, string? usuarioIdToken)
    {
        var jwt = new JwtBearerOptions
        {
            TokenValidationParameters = new TokenValidationParameters
            {
                ValidIssuer = Emisor,
                ValidAudience = Audiencia,
                IssuerSigningKey = Llave
            }
        };
        var monitor = Substitute.For<IOptionsMonitor<JwtBearerOptions>>();
        monitor.Get(JwtBearerDefaults.AuthenticationScheme).Returns(jwt);

        var http = new DefaultHttpContext
        {
            RequestServices = new ServiceCollection().AddSingleton(new ValidadorTokenFront(monitor)).BuildServiceProvider()
        };

        var claimsIdToken = new List<Claim>();
        if (usuarioIdToken is not null)
        {
            claimsIdToken.Add(new Claim("preferred_username", usuarioIdToken));
        }

        var idToken = new ClaimsIdentity(claimsIdToken, "oidc");
        var o = OpcionesOidc(habilitado: true);
        var contexto = new TokenValidatedContext(http, Esquema(), o, new ClaimsPrincipal(idToken), new AuthenticationProperties())
        {
            TokenEndpointResponse = new OpenIdConnectMessage { AccessToken = accessToken }
        };

        await o.Events.TokenValidated(contexto);
        return (contexto, http);
    }

    [Fact]
    public async Task AccessTokenValido_ArmaLaSesionConRolNombreYVencimiento()
    {
        var (contexto, _) = await Validar(Token(RolesUrgencias.Medico), "dra.medina");

        Assert.Equal(FrontSeguridadExtensions.EsquemaFront, contexto.Principal!.Identity!.AuthenticationType);
        Assert.Equal("dra.medina", contexto.Principal.FindFirst("nombre")!.Value);
        Assert.Equal(RolesUrgencias.Medico, contexto.Principal.FindFirst("rol")!.Value);
        Assert.NotNull(contexto.Properties!.ExpiresUtc);
        Assert.False(contexto.Properties.IsPersistent);
        Assert.False(contexto.Properties.AllowRefresh);
    }

    [Theory]
    [InlineData(true, null)]
    [InlineData(false, null)]
    [InlineData(false, "   ")]
    public async Task SinUsuarioEnIdToken_OConNombreEnElToken_NoAgregaOtroNombre(bool tokenConNombre, string? usuario)
    {
        var (contexto, _) = await Validar(Token(RolesUrgencias.Enfermeria, tokenConNombre), usuario);

        var nombres = contexto.Principal!.FindAll("nombre").ToList();
        Assert.Equal(tokenConNombre ? 1 : 0, nombres.Count);
    }

    [Fact]
    public async Task UsuarioDelIdToken_NoReemplazaElNombreDelAccessToken()
    {
        var (contexto, _) = await Validar(Token(RolesUrgencias.Medico, conNombre: true), "otro.usuario");

        Assert.Equal("Dra. Desde Token", Assert.Single(contexto.Principal!.FindAll("nombre")).Value);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("token-invalido")]
    [InlineData("ADMIN")]
    public async Task AccessTokenInvalidoOSinRol_RegresaAlLoginSinAcceso(string? caso)
    {
        var accessToken = caso == "ADMIN" ? Token("URG_ADMIN") : caso;

        var (contexto, http) = await Validar(accessToken, "alguien");

        Assert.Equal("/Login?error=sin_acceso", http.Response.Headers.Location.ToString());
        Assert.True(contexto.Result?.Handled);
    }
}
