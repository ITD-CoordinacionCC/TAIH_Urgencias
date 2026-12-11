using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.Tokens;
using NSubstitute;
using Urgencias.Application.Repositorios;
using Urgencias.Domain.Constantes;
using Urgencias.Domain.Entidades;
using Urgencias.Domain.Enums;
using Xunit;

namespace Urgencias.Tests.Front;

/// <summary>
/// Pruebas del front Razor Pages (Persona C): sesión, CSRF, permisos por rol, XSS y CSP.
/// </summary>
public sealed partial class FrontWebIntegrationTests : IClassFixture<FrontWebIntegrationTests.FrontFactory>
{
    private const string NombreMalicioso = "<script>alert('xss')</script>";

    private readonly FrontFactory _factory;

    public FrontWebIntegrationTests(FrontFactory factory)
    {
        _factory = factory;
    }

    public sealed class FrontFactory : WebApplicationFactory<Program>
    {
        public string SigningKey { get; } = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48));

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development");

            builder.ConfigureAppConfiguration((_, config) =>
            {
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Jwt:Issuer"] = "hospital-seguridad",
                    ["Jwt:Audience"] = "hospital-api",
                    ["Jwt:SigningKey"] = SigningKey,
                    ["Jwt:RequireHttpsMetadata"] = "false",
                    ["SeguridadApi:RateLimiting:PermitLimit"] = "1000",
                    ["SeguridadApi:RateLimiting:WindowSeconds"] = "60"
                });
            });

            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IIngresoUrgenciasRepositorio>();
                var repo = Substitute.For<IIngresoUrgenciasRepositorio>();
                repo.ListarActivosAsync(Arg.Any<EstadoIngresoUrgencias?>(), Arg.Any<CancellationToken>())
                    .Returns([
                        new IngresoUrgencias
                        {
                            Folio = "URG-20261210-40000001",
                            NombrePaciente = NombreMalicioso,
                            MotivoConsulta = "Dolor abdominal",
                            PrioridadActual = PrioridadTriage.Naranja,
                            Estado = EstadoIngresoUrgencias.EnEsperaDeAtencion
                        }
                    ]);
                services.AddSingleton(repo);
            });
        }

        public string GenerarToken(string rol, string? clave = null, DateTime? expira = null)
        {
            var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(clave ?? SigningKey));
            var token = new JwtSecurityToken(
                issuer: "hospital-seguridad",
                audience: "hospital-api",
                claims:
                [
                    new Claim(JwtRegisteredClaimNames.Sub, "usr-front"),
                    new Claim("nombre", "Usuario Front"),
                    new Claim("rol", rol),
                    new Claim("personalUuid", Guid.NewGuid().ToString("D"))
                ],
                notBefore: DateTime.UtcNow.AddMinutes(-5),
                expires: expira ?? DateTime.UtcNow.AddMinutes(30),
                signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256));

            return new JwtSecurityTokenHandler().WriteToken(token);
        }
    }

    [GeneratedRegex("name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"")]
    private static partial Regex AntiforgeryRegex();

    private HttpClient CrearCliente() =>
        _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    private static async Task<string> ObtenerAntiforgeryAsync(HttpClient client)
    {
        var html = await client.GetStringAsync("/Login");
        var match = AntiforgeryRegex().Match(html);
        Assert.True(match.Success, "La página de Login debe incluir el token antiforgery.");
        return WebUtility.HtmlDecode(match.Groups[1].Value);
    }

    private static async Task<HttpResponseMessage> EntrarComoAsync(HttpClient client, string rol)
    {
        var csrf = await ObtenerAntiforgeryAsync(client);
        return await client.PostAsync("/Login?handler=Desarrollo", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["rol"] = rol,
            ["__RequestVerificationToken"] = csrf
        }));
    }

    [Fact]
    public async Task Tablero_SinSesion_RedirigeAlLogin()
    {
        var respuesta = await CrearCliente().GetAsync("/");

        Assert.Equal(HttpStatusCode.Redirect, respuesta.StatusCode);
        Assert.Contains("/Login", respuesta.Headers.Location!.ToString());
    }

    [Fact]
    public async Task Login_IncluyeAntiforgeryYCabeceraCsp()
    {
        var respuesta = await CrearCliente().GetAsync("/Login");
        var html = await respuesta.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.Matches(AntiforgeryRegex(), html);
        Assert.True(respuesta.Headers.TryGetValues("Content-Security-Policy", out var csp));
        Assert.Contains("script-src 'self'", csp!.Single());
    }

    [Fact]
    public async Task Login_PostSinTokenAntiforgery_SeRechaza()
    {
        var respuesta = await CrearCliente().PostAsync("/Login?handler=Desarrollo",
            new FormUrlEncodedContent(new Dictionary<string, string> { ["rol"] = RolesUrgencias.Medico }));

        Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
    }

    [Fact]
    public async Task Login_ConJwtValido_AbreSesionYMuestraTableroConTextoCodificado()
    {
        var client = CrearCliente();
        var csrf = await ObtenerAntiforgeryAsync(client);

        var login = await client.PostAsync("/Login?handler=Token", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Token"] = _factory.GenerarToken(RolesUrgencias.Enfermeria),
            ["__RequestVerificationToken"] = csrf
        }));

        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);

        var tablero = await client.GetAsync("/");
        var html = await tablero.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, tablero.StatusCode);
        Assert.Contains("URG-20261210-40000001", html);
        Assert.DoesNotContain(NombreMalicioso, html);
        Assert.Contains("&lt;script&gt;", html);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public async Task Login_ConJwtInvalidoOVencido_NoAbreSesion(bool firmaIncorrecta, bool vencido)
    {
        var client = CrearCliente();
        var csrf = await ObtenerAntiforgeryAsync(client);
        var token = _factory.GenerarToken(
            RolesUrgencias.Medico,
            clave: firmaIncorrecta ? Convert.ToBase64String(RandomNumberGenerator.GetBytes(48)) : null,
            expira: vencido ? DateTime.UtcNow.AddMinutes(-2) : null);

        var tokenAlterado = firmaIncorrecta || vencido ? token : token + "x";

        var login = await client.PostAsync("/Login?handler=Token", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Token"] = tokenAlterado,
            ["__RequestVerificationToken"] = csrf
        }));

        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await client.GetAsync("/")).StatusCode);
    }

    [Fact]
    public async Task Login_ConRolAdministrador_SeRechaza()
    {
        var client = CrearCliente();
        var csrf = await ObtenerAntiforgeryAsync(client);

        var login = await client.PostAsync("/Login?handler=Token", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Token"] = _factory.GenerarToken("Administrador"),
            ["__RequestVerificationToken"] = csrf
        }));

        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        Assert.Contains("no tiene acceso", await login.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task SolicitarCirugia_ComoEnfermeria_SeNiega()
    {
        var client = CrearCliente();
        await EntrarComoAsync(client, RolesUrgencias.Enfermeria);

        var respuesta = await client.GetAsync("/Quirofano/Solicitar");

        Assert.Equal(HttpStatusCode.Redirect, respuesta.StatusCode);
        Assert.Contains("/Login", respuesta.Headers.Location!.ToString());
    }

    [Fact]
    public async Task SolicitarCirugia_ComoMedico_MuestraCatalogoDeQuirofano()
    {
        var client = CrearCliente();
        await EntrarComoAsync(client, RolesUrgencias.Medico);

        var respuesta = await client.GetAsync("/Quirofano/Solicitar?folio=URG-20261210-40000001");
        var html = await respuesta.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.Contains("PRC-001", html);
        Assert.Contains("URG-20261210-40000001", html);
    }

    [Fact]
    public async Task EnviarAPiso_ComoEnfermeria_SeNiega()
    {
        var client = CrearCliente();
        await EntrarComoAsync(client, RolesUrgencias.Enfermeria);

        var respuesta = await client.GetAsync("/Piso/Solicitar");

        Assert.Equal(HttpStatusCode.Redirect, respuesta.StatusCode);
        Assert.Contains("/Login", respuesta.Headers.Location!.ToString());
    }

    [Fact]
    public async Task EnviarAPiso_ComoMedico_MuestraDisponibilidadSimulada()
    {
        var client = CrearCliente();
        await EntrarComoAsync(client, RolesUrgencias.Medico);

        var respuesta = await client.GetAsync("/Piso/Solicitar?folio=URG-20261210-40000002");
        var html = await respuesta.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.Contains("Terapia intensiva", html);
        Assert.Contains("URG-20261210-40000002", html);
    }

    [Fact]
    public async Task Salud_SinToken_RespondeConLaReplicaYSinDatosDePacientes()
    {
        var respuesta = await CrearCliente().GetAsync("/salud");
        var json = await respuesta.Content.ReadAsStringAsync();

        // 200 si MongoDB responde, 503 si no está levantado; nunca pide token ni redirige al login.
        Assert.True(
            respuesta.StatusCode is HttpStatusCode.OK or HttpStatusCode.ServiceUnavailable,
            $"Estado inesperado: {(int)respuesta.StatusCode}");
        Assert.Contains("\"replica\"", json);
        Assert.DoesNotContain("URG-", json);
    }

    [Theory]
    [InlineData("/Recepcion/Registrar", RolesUrgencias.Enfermeria)]
    [InlineData("/Recepcion/Registrar", RolesUrgencias.Medico)]
    [InlineData("/Triage/Clasificar", RolesUrgencias.Recepcionista)]
    [InlineData("/Valoracion/Atender", RolesUrgencias.Enfermeria)]
    [InlineData("/Valoracion/Atender", RolesUrgencias.Recepcionista)]
    [InlineData("/Valoracion/Notas", RolesUrgencias.Enfermeria)]
    [InlineData("/Atencion/Historial", RolesUrgencias.Recepcionista)]
    [InlineData("/Egreso/Egresar", RolesUrgencias.Enfermeria)]
    [InlineData("/Egreso/Reporte", RolesUrgencias.Recepcionista)]
    [InlineData("/Atencion/Estabilizacion", RolesUrgencias.Recepcionista)]
    [InlineData("/Valoracion/Sangre", RolesUrgencias.Enfermeria)]
    [InlineData("/Valoracion/Imagenologia", RolesUrgencias.Enfermeria)]
    [InlineData("/Valoracion/Medicamentos", RolesUrgencias.Enfermeria)]
    [InlineData("/Atencion/Administracion", RolesUrgencias.Medico)]
    [InlineData("/Atencion/Administracion", RolesUrgencias.Recepcionista)]
    [InlineData("/Valoracion/Consentimiento", RolesUrgencias.Enfermeria)]
    [InlineData("/Atencion/Solicitudes", RolesUrgencias.Recepcionista)]
    public async Task PantallaDeOtroRol_SeNiega(string pagina, string rol)
    {
        var client = CrearCliente();
        await EntrarComoAsync(client, rol);

        var respuesta = await client.GetAsync(pagina);

        Assert.Equal(HttpStatusCode.Redirect, respuesta.StatusCode);
        Assert.Contains("/Login", respuesta.Headers.Location!.ToString());
    }

    [Theory]
    [InlineData("/Recepcion/Registrar", RolesUrgencias.Recepcionista, "Paciente no identificado")]
    [InlineData("/Triage/Clasificar?folio=URG-20261210-40000001", RolesUrgencias.Enfermeria, "Signos vitales")]
    [InlineData("/Triage/Clasificar?folio=URG-20261210-40000001", RolesUrgencias.Medico, "Signos vitales")]
    [InlineData("/Valoracion/Atender?folio=URG-20261210-40000001", RolesUrgencias.Medico, "Diagnóstico CIE-10")]
    [InlineData("/Valoracion/Notas?folio=URG-20261210-40000001", RolesUrgencias.Medico, "Nota de evolución")]
    [InlineData("/Atencion/Historial", RolesUrgencias.Enfermeria, "Historial de atención")]
    [InlineData("/Egreso/Egresar?folio=URG-20261210-40000001", RolesUrgencias.Medico, "Egreso del paciente")]
    [InlineData("/Egreso/Reporte", RolesUrgencias.Enfermeria, "Reporte de atención")]
    [InlineData("/Atencion/Estabilizacion?folio=URG-20261210-40000001", RolesUrgencias.Enfermeria, "Maniobra de estabilización")]
    [InlineData("/Valoracion/Sangre?folio=URG-20261210-40000001", RolesUrgencias.Medico, "Sangre de estabilización")]
    [InlineData("/Valoracion/Imagenologia?folio=URG-20261210-40000001", RolesUrgencias.Medico, "Solicitar estudio")]
    [InlineData("/Valoracion/Medicamentos?folio=URG-20261210-40000001", RolesUrgencias.Medico, "Revisar alergias")]
    [InlineData("/Atencion/Administracion?folio=URG-20261210-40000001", RolesUrgencias.Enfermeria, "Registrar administración")]
    [InlineData("/Valoracion/Consentimiento?folio=URG-20261210-40000001", RolesUrgencias.Medico, "La carta ya está firmada en papel")]
    [InlineData("/Atencion/Solicitudes?folio=URG-20261210-40000001", RolesUrgencias.Enfermeria, "Solicitudes a otros módulos")]
    public async Task PantallaDeSuRol_Abre(string pagina, string rol, string textoEsperado)
    {
        var client = CrearCliente();
        await EntrarComoAsync(client, rol);

        var respuesta = await client.GetAsync(pagina);
        var html = WebUtility.HtmlDecode(await respuesta.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.Contains(textoEsperado, html);
    }

    [Fact]
    public async Task Recepcion_RegistrarSinAntiforgery_SeRechaza()
    {
        var client = CrearCliente();
        await EntrarComoAsync(client, RolesUrgencias.Recepcionista);

        var respuesta = await client.PostAsync("/Recepcion/Registrar?handler=NoIdentificado", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["NoIdentificado.MotivoConsulta"] = "Inconsciente",
            ["NoIdentificado.DescripcionFisica"] = "Hombre adulto"
        }));

        Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
    }

    [Fact]
    public async Task Login_SinSsoConfigurado_NoMuestraBotonYElHandlerNoExiste()
    {
        var client = CrearCliente();
        var html = WebUtility.HtmlDecode(await client.GetStringAsync("/Login"));
        Assert.DoesNotContain("Entrar con Seguridad Informática", html);

        var csrf = await ObtenerAntiforgeryAsync(client);
        var respuesta = await client.PostAsync("/Login?handler=Sso", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = csrf
        }));

        Assert.Equal(HttpStatusCode.NotFound, respuesta.StatusCode);
    }

    [Fact]
    public async Task Tablero_Enfermeria_VeAlertasDeAlmacenConBotonConfirmar()
    {
        var client = CrearCliente();
        await EntrarComoAsync(client, RolesUrgencias.Enfermeria);

        var html = WebUtility.HtmlDecode(await client.GetStringAsync("/"));

        Assert.Contains("Alertas de insumos", html);
        Assert.Contains("Catéter intravenoso 18G", html);
        Assert.Contains("Confirmar", html);
    }

    [Fact]
    public async Task Tablero_Recepcion_NoVeAlertasDeAlmacen()
    {
        var client = CrearCliente();
        await EntrarComoAsync(client, RolesUrgencias.Recepcionista);

        var html = WebUtility.HtmlDecode(await client.GetStringAsync("/"));

        Assert.DoesNotContain("Alertas de insumos", html);
    }

    [Fact]
    public async Task Login_ReturnUrlExterna_NoRedirigeFueraDelSitio()
    {
        var client = CrearCliente();
        var csrf = await ObtenerAntiforgeryAsync(client);

        var login = await client.PostAsync("/Login?handler=Desarrollo", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["rol"] = RolesUrgencias.Medico,
            ["ReturnUrl"] = "https://sitio-malicioso.example/robar",
            ["__RequestVerificationToken"] = csrf
        }));

        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
        Assert.DoesNotContain("sitio-malicioso", login.Headers.Location!.ToString());
    }
}
