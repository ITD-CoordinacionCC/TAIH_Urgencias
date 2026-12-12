using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Urgencias.Domain.Constantes;
using Urgencias.Web.Seguridad;
using Xunit;

namespace Urgencias.Tests.Front;

/// <summary>
/// Login con token pegado y SSO (Persona C): el front valida el JWT con los mismos parámetros que la API,
/// tanto con llave fija como con las llaves públicas del JWKS de Seguridad.
/// </summary>
public sealed class ValidadorTokenFrontTests
{
    private const string Emisor = "hospital-seguridad";
    private const string Audiencia = "hospital-api";
    private static readonly SymmetricSecurityKey Llave = new(Enumerable.Range(1, 48).Select(i => (byte)i).ToArray());

    private static string Token(string rol, SecurityKey? llave = null, DateTime? expira = null) =>
        new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = Emisor,
            Audience = Audiencia,
            Subject = new ClaimsIdentity([new Claim("sub", "usuario-1"), new Claim("rol", rol)]),
            NotBefore = DateTime.UtcNow.AddMinutes(-5),
            Expires = expira ?? DateTime.UtcNow.AddMinutes(30),
            SigningCredentials = new SigningCredentials(llave ?? Llave, SecurityAlgorithms.HmacSha256)
        });

    private static ValidadorTokenFront Crear(IConfigurationManager<OpenIdConnectConfiguration>? jwks = null)
    {
        var opciones = new JwtBearerOptions
        {
            ConfigurationManager = jwks,
            TokenValidationParameters = new TokenValidationParameters
            {
                ValidIssuer = Emisor,
                ValidAudience = Audiencia,
                IssuerSigningKey = jwks is null ? Llave : null,
                ClockSkew = TimeSpan.Zero
            }
        };
        var monitor = Substitute.For<IOptionsMonitor<JwtBearerOptions>>();
        monitor.Get(JwtBearerDefaults.AuthenticationScheme).Returns(opciones);
        return new ValidadorTokenFront(monitor);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    public async Task TokenVacio_PideElTokenCompleto(string? token)
    {
        var r = await Crear().ValidarAsync(token);

        Assert.False(r.Exito);
        Assert.Contains("token completo", r.MensajeError);
    }

    [Fact]
    public async Task TokenDemasiadoLargo_SeRechazaSinValidar()
    {
        var r = await Crear().ValidarAsync(new string('a', 8193));

        Assert.False(r.Exito);
    }

    [Fact]
    public async Task TokenValido_CreaLaIdentidadDelFrontConSuVencimiento()
    {
        var r = await Crear().ValidarAsync($"  {Token(RolesUrgencias.Medico)}  ");

        Assert.True(r.Exito);
        Assert.Null(r.MensajeError);
        Assert.Equal(FrontSeguridadExtensions.EsquemaFront, r.Principal!.Identity!.AuthenticationType);
        Assert.Equal("usuario-1", r.Principal.Identity.Name);
        Assert.True(r.Expira > DateTimeOffset.UtcNow);
    }

    [Theory]
    [InlineData("no.es.un.jwt")]
    [InlineData("basura")]
    public async Task TokenMalFormado_NoEsValido(string token)
    {
        var r = await Crear().ValidarAsync(token);

        Assert.Contains("no es válido", r.MensajeError);
    }

    [Fact]
    public async Task TokenFirmadoConOtraLlave_NoEsValido()
    {
        var otra = new SymmetricSecurityKey(Enumerable.Repeat((byte)7, 48).ToArray());

        var r = await Crear().ValidarAsync(Token(RolesUrgencias.Medico, otra));

        Assert.False(r.Exito);
    }

    [Fact]
    public async Task TokenVencido_NoEsValido()
    {
        var r = await Crear().ValidarAsync(Token(RolesUrgencias.Medico, expira: DateTime.UtcNow.AddMinutes(-1)));

        Assert.False(r.Exito);
    }

    [Theory]
    [InlineData("URG_ADMIN")]
    [InlineData("FARMACIA_QUIMICO")]
    public async Task RolSinAccesoAUrgencias_SeRechaza(string rol)
    {
        var r = await Crear().ValidarAsync(Token(rol));

        Assert.False(r.Exito);
        Assert.Contains("no tiene acceso", r.MensajeError);
    }

    [Fact]
    public async Task ConJwks_UsaLasLlavesPublicasDeSeguridad()
    {
        var configuracion = new OpenIdConnectConfiguration();
        configuracion.SigningKeys.Add(Llave);
        var jwks = Substitute.For<IConfigurationManager<OpenIdConnectConfiguration>>();
        jwks.GetConfigurationAsync(Arg.Any<CancellationToken>()).Returns(configuracion);

        var r = await Crear(jwks).ValidarAsync(Token(RolesUrgencias.Enfermeria));

        Assert.True(r.Exito);
    }

    [Theory]
    [InlineData(typeof(HttpRequestException))]
    [InlineData(typeof(InvalidOperationException))]
    [InlineData(typeof(IOException))]
    public async Task ConJwks_SeguridadNoResponde_LoAvisa(Type tipo)
    {
        var jwks = Substitute.For<IConfigurationManager<OpenIdConnectConfiguration>>();
        jwks.GetConfigurationAsync(Arg.Any<CancellationToken>()).ThrowsAsync((Exception)Activator.CreateInstance(tipo, "sin conexión")!);

        var r = await Crear(jwks).ValidarAsync(Token(RolesUrgencias.Medico));

        Assert.False(r.Exito);
        Assert.Contains("No se pudo consultar a Seguridad", r.MensajeError);
    }
}
