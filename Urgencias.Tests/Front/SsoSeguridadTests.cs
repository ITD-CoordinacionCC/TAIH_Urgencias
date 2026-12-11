using System.Net;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Urgencias.Web.Seguridad;
using Xunit;

namespace Urgencias.Tests.Front;

/// <summary>
/// Login SSO con Seguridad (contrato SEG v1.3, sección 11): el botón manda a /connect/authorize
/// con Authorization Code + PKCE S256, response_mode=query y el client_id registrado.
/// El discovery de Seguridad se reemplaza por una configuración fija (no hay red en las pruebas).
/// </summary>
public sealed partial class SsoSeguridadTests : IClassFixture<SsoSeguridadTests.SsoFactory>
{
    private const string UrlSeguridad = "http://seguridad.prueba:5089";

    private readonly SsoFactory _factory;

    public SsoSeguridadTests(SsoFactory factory)
    {
        _factory = factory;
    }

    public sealed class SsoFactory : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            // Production: con SSO activo, el login con token pegado y el de prueba quedan apagados.
            builder.UseEnvironment("Production");

            builder.ConfigureAppConfiguration((_, config) =>
            {
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Jwt:Issuer"] = "hospital-seguridad",
                    ["Jwt:Audience"] = "hospital-api",
                    ["Jwt:SigningKey"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48)),
                    ["Jwt:RequireHttpsMetadata"] = "false",
                    ["Seguridad:Url"] = UrlSeguridad,
                    ["Seguridad:ClientId"] = "urg-web",
                    ["Seguridad:ClientSecret"] = "secreto-solo-de-prueba"
                });
            });

            builder.ConfigureTestServices(services =>
            {
                // Configure (no PostConfigure): debe quedar antes de que el framework arme el ConfigurationManager.
                services.Configure<OpenIdConnectOptions>(SsoSeguridadExtensions.EsquemaSso, o =>
                {
                    o.Configuration = new OpenIdConnectConfiguration
                    {
                        Issuer = "hospital-seguridad",
                        AuthorizationEndpoint = $"{UrlSeguridad}/connect/authorize",
                        TokenEndpoint = $"{UrlSeguridad}/connect/token",
                        EndSessionEndpoint = $"{UrlSeguridad}/connect/logout"
                    };
                });
            });
        }
    }

    [GeneratedRegex("name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"")]
    private static partial Regex AntiforgeryRegex();

    private HttpClient CrearCliente() =>
        _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    [Fact]
    public async Task Login_ConSsoEnProduccion_MuestraBotonYNoPideToken()
    {
        var html = WebUtility.HtmlDecode(await CrearCliente().GetStringAsync("/Login"));

        Assert.Contains("Entrar con Seguridad Informática", html);
        Assert.DoesNotContain("Token (JWT)", html);
        Assert.DoesNotContain("Acceso de prueba", html);
    }

    [Fact]
    public async Task BotonSso_RedirigeASeguridadConPkceYClientId()
    {
        var client = CrearCliente();
        var html = await client.GetStringAsync("/Login");
        var csrf = WebUtility.HtmlDecode(AntiforgeryRegex().Match(html).Groups[1].Value);

        var respuesta = await client.PostAsync("/Login?handler=Sso", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = csrf,
            ["ReturnUrl"] = "/Index"
        }));

        Assert.Equal(HttpStatusCode.Redirect, respuesta.StatusCode);
        var destino = respuesta.Headers.Location!.ToString();
        Assert.StartsWith($"{UrlSeguridad}/connect/authorize", destino);
        Assert.Contains("client_id=urg-web", destino);
        Assert.Contains("response_type=code", destino);
        // Con response_type=code, "query" es el modo por defecto del estándar: .NET no lo escribe en la URL.
        Assert.DoesNotContain("response_mode=form_post", destino);
        Assert.Contains("code_challenge_method=S256", destino);
        Assert.Contains("code_challenge=", destino);
        Assert.Contains("scope=openid", destino);
        Assert.Contains("redirect_uri=http%3A%2F%2Flocalhost%2Fsignin-oidc", destino);
        Assert.DoesNotContain("secreto-solo-de-prueba", destino);
    }

    [Fact]
    public async Task LoginConTokenPegado_ConSsoEnProduccion_NoExiste()
    {
        var client = CrearCliente();
        var html = await client.GetStringAsync("/Login");
        var csrf = WebUtility.HtmlDecode(AntiforgeryRegex().Match(html).Groups[1].Value);

        var respuesta = await client.PostAsync("/Login?handler=Token", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = csrf,
            ["Token"] = "eyJ.cualquier.cosa"
        }));

        Assert.Equal(HttpStatusCode.NotFound, respuesta.StatusCode);
    }

    [Fact]
    public async Task RegresoDeSeguridadConAccessDenied_MuestraAvisoSinRol()
    {
        var html = WebUtility.HtmlDecode(await CrearCliente().GetStringAsync("/Login?error=sin_acceso"));

        Assert.Contains("no tiene un rol del módulo de Urgencias", html);
    }
}
