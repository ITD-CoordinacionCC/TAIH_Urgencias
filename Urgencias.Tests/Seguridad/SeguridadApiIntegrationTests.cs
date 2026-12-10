using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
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
using Xunit;

namespace Urgencias.Tests.Seguridad;

public sealed class SeguridadApiIntegrationTests
{
    private sealed class UrgenciasWebFactory : WebApplicationFactory<Program>
    {
        public string SigningKey { get; } = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48));
        public string Issuer { get; } = "hospital-seguridad";
        public string Audience { get; } = "hospital-api";

        private readonly int _permitLimit;
        private readonly long _maxBodyBytes;

        public UrgenciasWebFactory(int permitLimit = 100, long maxBodyBytes = 4096)
        {
            _permitLimit = permitLimit;
            _maxBodyBytes = maxBodyBytes;
        }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development");

            builder.ConfigureAppConfiguration((_, config) =>
            {
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Jwt:Issuer"] = Issuer,
                    ["Jwt:Audience"] = Audience,
                    ["Jwt:SigningKey"] = SigningKey,
                    ["Jwt:RequireHttpsMetadata"] = "false",
                    ["SeguridadApi:MaxRequestBodyBytes"] = _maxBodyBytes.ToString(),
                    ["SeguridadApi:TimeoutPeticionSegundos"] = "15",
                    ["SeguridadApi:RateLimiting:PermitLimit"] = _permitLimit.ToString(),
                    ["SeguridadApi:RateLimiting:WindowSeconds"] = "60",
                    ["SeguridadApi:RateLimiting:QueueLimit"] = "0"
                });
            });

            builder.ConfigureTestServices(services =>
            {
                // Sustituimos repositorios MongoDB para probar seguridad HTTP sin requerir Docker encendido.
                services.RemoveAll<IValidacionDerechohabienciaRepositorio>();
                services.RemoveAll<INotificacionTrabajoSocialRepositorio>();
                services.RemoveAll<IIngresoUrgenciasRepositorio>();
                services.AddScoped(_ => Substitute.For<IValidacionDerechohabienciaRepositorio>());
                services.AddScoped(_ => Substitute.For<INotificacionTrabajoSocialRepositorio>());
                var ingresoRepo = Substitute.For<IIngresoUrgenciasRepositorio>();
                ingresoRepo.ListarActivosAsync(Arg.Any<Urgencias.Domain.Enums.EstadoIngresoUrgencias?>(), Arg.Any<CancellationToken>())
                    .Returns([]);
                services.AddSingleton(ingresoRepo);
            });
        }

        public string GenerarToken(
            string usuarioId,
            IEnumerable<string> roles,
            string? claveOverride = null,
            DateTime? expiraUtc = null)
        {
            var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(claveOverride ?? SigningKey));
            var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

            var claims = new List<Claim>
            {
                new(JwtRegisteredClaimNames.Sub, usuarioId),
                new("nombre", $"Usuario {usuarioId}"),
                new("personalUuid", Guid.NewGuid().ToString("D"))
            };

            foreach (var rol in roles)
            {
                // CONTRATO-HOSPITAL.md: RoleClaimType = "rol" con MapInboundClaims = false
                claims.Add(new Claim("rol", rol));
            }

            var token = new JwtSecurityToken(
                issuer: Issuer,
                audience: Audience,
                claims: claims,
                notBefore: DateTime.UtcNow.AddMinutes(-5),
                expires: expiraUtc ?? DateTime.UtcNow.AddMinutes(15),
                signingCredentials: creds);

            return new JwtSecurityTokenHandler().WriteToken(token);
        }
    }

    [Fact]
    public async Task Api_SinToken_Retorna401Unauthorized()
    {
        using var factory = new UrgenciasWebFactory();
        var client = factory.CreateClient();

        var respuesta = await client.GetAsync("/api/consultorios/disponibles");

        Assert.Equal(HttpStatusCode.Unauthorized, respuesta.StatusCode);
        Assert.Equal("application/json", respuesta.Content.Headers.ContentType?.MediaType);
        var cuerpo = await respuesta.Content.ReadAsStringAsync();
        Assert.Contains("\"errors\"", cuerpo);
        Assert.Contains("\"code\"", cuerpo);
        Assert.Contains("\"detail\"", cuerpo);
    }

    [Fact]
    public async Task Api_TokenFirmadoConClaveInvalida_Retorna401Unauthorized()
    {
        using var factory = new UrgenciasWebFactory();
        var client = factory.CreateClient();
        var tokenFalso = factory.GenerarToken("usr-1", [RolesUrgencias.Recepcionista], claveOverride: "otra-clave-completamente-distinta-1234567890");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokenFalso);

        var respuesta = await client.GetAsync("/api/consultorios/disponibles");

        Assert.Equal(HttpStatusCode.Unauthorized, respuesta.StatusCode);
    }

    [Fact]
    public async Task Api_TokenExpirado_Retorna401Unauthorized()
    {
        using var factory = new UrgenciasWebFactory();
        var client = factory.CreateClient();
        var tokenExpirado = factory.GenerarToken("usr-1", [RolesUrgencias.Recepcionista], expiraUtc: DateTime.UtcNow.AddMinutes(-2));
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokenExpirado);

        var respuesta = await client.GetAsync("/api/consultorios/disponibles");

        Assert.Equal(HttpStatusCode.Unauthorized, respuesta.StatusCode);
    }

    [Theory]
    [InlineData("Administrador")]
    [InlineData("Admin")]
    [InlineData("RolDesconocido")]
    public async Task Api_RolAdministradorODesconocido_Retorna403Forbidden(string rolProhibido)
    {
        using var factory = new UrgenciasWebFactory();
        var client = factory.CreateClient();
        var token = factory.GenerarToken("admin-1", [rolProhibido]);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var respuesta = await client.GetAsync("/api/consultorios/disponibles");

        Assert.Equal(HttpStatusCode.Forbidden, respuesta.StatusCode);
    }

    [Fact]
    public async Task Api_TokenConRolRecepcionistaYAdministrador_EsBloqueadoCon403Forbidden()
    {
        using var factory = new UrgenciasWebFactory();
        var client = factory.CreateClient();
        var token = factory.GenerarToken("mix-1", [RolesUrgencias.Recepcionista, "Administrador"]);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var respuesta = await client.GetAsync("/api/consultorios/disponibles");

        Assert.Equal(HttpStatusCode.Forbidden, respuesta.StatusCode);
    }

    [Fact]
    public async Task Api_MedicoIntentandoValidarDerechohabiencia_Retorna403Forbidden()
    {
        using var factory = new UrgenciasWebFactory();
        var client = factory.CreateClient();
        var token = factory.GenerarToken("med-1", [RolesUrgencias.Medico]);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var payload = new StringContent(
            $"{{\"pacienteUuid\":\"{Guid.NewGuid()}\"}}",
            Encoding.UTF8,
            "application/json");

        var respuesta = await client.PostAsync("/api/recepcion/derechohabiencia/validar", payload);

        Assert.Equal(HttpStatusCode.Forbidden, respuesta.StatusCode);
    }

    [Fact]
    public async Task Api_RecepcionistaConTokenValido_AccedeACU01YRecibeCabecerasDeSeguridad()
    {
        using var factory = new UrgenciasWebFactory();
        var client = factory.CreateClient();
        var token = factory.GenerarToken("rec-1", [RolesUrgencias.Recepcionista]);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var respuesta = await client.GetAsync("/api/consultorios/disponibles");

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.Equal("nosniff", respuesta.Headers.GetValues("X-Content-Type-Options").First());
        Assert.Equal("DENY", respuesta.Headers.GetValues("X-Frame-Options").First());
    }

    [Fact]
    public async Task Api_IntentoInyeccionNoSqlEnQuery_Retorna400BadRequest()
    {
        using var factory = new UrgenciasWebFactory();
        var client = factory.CreateClient();
        var token = factory.GenerarToken("rec-1", [RolesUrgencias.Recepcionista]);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var respuesta = await client.GetAsync("/api/consultorios/disponibles?area=$where");

        Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
        Assert.Equal("application/json", respuesta.Content.Headers.ContentType?.MediaType);
        var cuerpo = await respuesta.Content.ReadAsStringAsync();
        Assert.Contains("\"errors\"", cuerpo);
    }

    [Fact]
    public async Task Api_CuerpoSuperiorAlLimiteConfigurado_Retorna413PayloadTooLarge()
    {
        using var factory = new UrgenciasWebFactory(maxBodyBytes: 2048);
        var client = factory.CreateClient();
        var token = factory.GenerarToken("rec-1", [RolesUrgencias.Recepcionista]);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var textoGigante = new string('A', 4096);
        var payload = new StringContent(
            $"{{\"pacienteUuid\":\"{Guid.NewGuid()}\",\"observacionesMotivoRechazo\":\"{textoGigante}\"}}",
            Encoding.UTF8,
            "application/json");

        var respuesta = await client.PostAsync("/api/recepcion/derechohabiencia/validar", payload);

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, respuesta.StatusCode);
    }

    [Fact]
    public async Task Api_ExcederRateLimit_Retorna429TooManyRequests()
    {
        using var factory = new UrgenciasWebFactory(permitLimit: 3);
        var client = factory.CreateClient();
        var token = factory.GenerarToken("rec-rate-1", [RolesUrgencias.Recepcionista]);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        for (var i = 0; i < 3; i++)
        {
            var ok = await client.GetAsync("/api/consultorios/disponibles");
            Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        }

        var bloqueada = await client.GetAsync("/api/consultorios/disponibles");

        Assert.Equal(HttpStatusCode.TooManyRequests, bloqueada.StatusCode);
        Assert.Equal("application/json", bloqueada.Content.Headers.ContentType?.MediaType);
        var cuerpo = await bloqueada.Content.ReadAsStringAsync();
        Assert.Contains("LIMITE_PETICIONES_EXCEDIDO", cuerpo);
    }

    [Fact]
    public async Task FrontRazorPages_SigueFuncionandoSinRomperTrabajoDePersonaC()
    {
        using var factory = new UrgenciasWebFactory();
        var client = factory.CreateClient();

        var respuesta = await client.GetAsync("/");

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
    }

    [Fact]
    public async Task ApiTriage_RecepcionistaIntentandoRegistrarSignosVitales_Retorna403Forbidden()
    {
        using var factory = new UrgenciasWebFactory();
        var client = factory.CreateClient();
        var token = factory.GenerarToken("rec-1", [RolesUrgencias.Recepcionista]);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var payload = new StringContent(
            "{\"folio\":\"URG-001\",\"presionSistolicaMmHg\":120,\"presionDiastolicaMmHg\":80,\"frecuenciaCardiacaLpm\":75,\"frecuenciaRespiratoriaRpm\":16,\"temperaturaCelsius\":36.5,\"saturacionOxigenoPorcentaje\":98,\"escalaDolorEva\":2,\"escalaGlasgow\":15}",
            Encoding.UTF8,
            "application/json");

        var respuesta = await client.PostAsync("/api/triage/signos-vitales", payload);

        Assert.Equal(HttpStatusCode.Forbidden, respuesta.StatusCode);
    }

    [Fact]
    public async Task ApiTriageTablero_CacheSalidaCortaResponde200YNoFiltraAUsuarioNoAutenticado()
    {
        using var factory = new UrgenciasWebFactory();
        var clienteAuth = factory.CreateClient();
        var token = factory.GenerarToken("enf-1", [RolesUrgencias.Enfermeria]);
        clienteAuth.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var r1 = await clienteAuth.GetAsync("/api/triage/tablero");
        var r2 = await clienteAuth.GetAsync("/api/triage/tablero");

        Assert.Equal(HttpStatusCode.OK, r1.StatusCode);
        Assert.Equal(HttpStatusCode.OK, r2.StatusCode);

        // El caché de salida nunca debe responder a un cliente sin token.
        var clienteSinToken = factory.CreateClient();
        var rSinToken = await clienteSinToken.GetAsync("/api/triage/tablero");
        Assert.Equal(HttpStatusCode.Unauthorized, rSinToken.StatusCode);

        // Gracias al caché de 3s, el repositorio solo debió consultarse 1 vez para r1 y r2.
        var repo = factory.Services.GetRequiredService<IIngresoUrgenciasRepositorio>();
        await repo.Received(1).ListarActivosAsync(null, Arg.Any<CancellationToken>());
    }
}
