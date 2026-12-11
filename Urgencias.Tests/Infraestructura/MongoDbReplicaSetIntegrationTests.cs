using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using MongoDB.Bson;
using MongoDB.Driver;
using Urgencias.Application.CasosUso.Recepcion.RegistrarIngresoUrgencias;
using Urgencias.Application.CasosUso.Recepcion.ValidarDerechohabiencia;
using Urgencias.Application.CasosUso.Triage.AsignarPacienteAConsultorio;
using Urgencias.Application.CasosUso.Triage.ClasificarPrioridad;
using Urgencias.Application.CasosUso.Triage.ConsultarTableroEspera;
using Urgencias.Application.CasosUso.Triage.RegistrarSignosVitales;
using Urgencias.Application.Repositorios;
using Urgencias.Domain.Constantes;
using Urgencias.Domain.Entidades;
using Urgencias.Domain.Enums;
using Xunit;

namespace Urgencias.Tests.Infraestructura;

/// <summary>
/// Prueba real de punta a punta contra el MongoDB en Docker (docker-compose.yml).
/// Si Docker/MongoDB no está encendido en 127.0.0.1:27017, termina sin fallar para no romper CI sin Docker.
/// Cuando Docker está encendido, guarda documentos reales en las 4 colecciones de "urgencias_issste"
/// (validaciones_derechohabiencia, notificaciones_trabajo_social, ingresos_urgencias y solicitudes_externas).
/// </summary>
public sealed class MongoDbReplicaSetIntegrationTests
{
    private static readonly JsonSerializerOptions JsonOpciones = new(JsonSerializerDefaults.Web);

    private sealed class MongoRealWebFactory : WebApplicationFactory<Program>
    {
        private readonly string _signingKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48));
        private readonly string _mongoConnectionString;

        public MongoRealWebFactory(string mongoConnectionString) => _mongoConnectionString = mongoConnectionString;

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development");
            builder.ConfigureAppConfiguration((_, config) =>
            {
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["MongoDb:ConnectionString"] = _mongoConnectionString,
                    ["MongoDb:DatabaseName"] = "urgencias_issste",
                    ["Jwt:Issuer"] = "hospital-seguridad",
                    ["Jwt:Audience"] = "hospital-api",
                    ["Jwt:SigningKey"] = _signingKey,
                    ["Jwt:RequireHttpsMetadata"] = "false"
                });
            });
        }

        public HttpClient CrearClienteConRol(string usuarioId, string rol, string? modulo = null)
        {
            var client = CreateClient();
            var creds = new SigningCredentials(
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_signingKey)),
                SecurityAlgorithms.HmacSha256);

            var claims = new List<Claim>
            {
                new(JwtRegisteredClaimNames.Sub, usuarioId),
                new("rol", rol),
                new("personalUuid", Guid.NewGuid().ToString("D"))
            };

            if (!string.IsNullOrWhiteSpace(modulo))
            {
                claims.Add(new Claim("modulo", modulo));
            }

            var token = new JwtSecurityToken(
                issuer: "hospital-seguridad",
                audience: "hospital-api",
                claims: claims,
                notBefore: DateTime.UtcNow.AddMinutes(-2),
                expires: DateTime.UtcNow.AddMinutes(15),
                signingCredentials: creds);

            client.DefaultRequestHeaders.Authorization =
                new AuthenticationHeaderValue("Bearer", new JwtSecurityTokenHandler().WriteToken(token));

            return client;
        }
    }

    [Fact]
    public async Task FlujoRealContraMongoDb_PersisteEnLas4ColeccionesYRespetaIdempotencia()
    {
        var connectionString = ResolverCadenaMongoLocal();
        if (!MongoLocalAccesible(connectionString))
        {
            return;
        }

        using var factory = new MongoRealWebFactory(connectionString);
        var recepcion = factory.CrearClienteConRol("rec-mongo-01", RolesUrgencias.Recepcionista);
        var enfermeria = factory.CrearClienteConRol("enf-mongo-01", RolesUrgencias.Enfermeria);

        // 1. CU02 Vigente -> guarda en validaciones_derechohabiencia
        var sufijo = Guid.NewGuid().ToString("N")[8..];
        var pacienteVigente = Guid.Parse($"22222222-{sufijo[..4]}-{sufijo[4..8]}-{sufijo[8..12]}-{sufijo[12..24]}");

        var rCu02Ok = await recepcion.PostAsJsonAsync(
            "/api/recepcion/derechohabiencia/validar",
            new ValidarDerechohabienciaCommand(pacienteVigente));
        Assert.Equal(HttpStatusCode.OK, rCu02Ok.StatusCode);

        // 2. CU02 Vencido -> guarda rechazo en validaciones_derechohabiencia y aviso en notificaciones_trabajo_social
        var pacienteVencido = Guid.Parse($"11111111-{sufijo[..4]}-{sufijo[4..8]}-{sufijo[8..12]}-{sufijo[12..24]}");
        var rCu02Rechazo = await recepcion.PostAsJsonAsync(
            "/api/recepcion/derechohabiencia/validar",
            new ValidarDerechohabienciaCommand(pacienteVencido, "Prueba real contra MongoDB"));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, rCu02Rechazo.StatusCode);

        // 3. CU03 -> guarda en ingresos_urgencias
        var rCu03 = await recepcion.PostAsJsonAsync(
            "/api/recepcion/ingresos",
            new RegistrarIngresoUrgenciasCommand(
                pacienteVigente,
                "Dolor torácico agudo (prueba real MongoDB)",
                FormaLlegada.Ambulancia,
                TipoDerechohabiente.Trabajador,
                ResponsableNombre: "Familiar de prueba"));
        Assert.Equal(HttpStatusCode.Created, rCu03.StatusCode);
        var ingreso = await rCu03.Content.ReadFromJsonAsync<RegistrarIngresoUrgenciasResponse>(JsonOpciones);
        Assert.NotNull(ingreso);

        // 4. CU07 -> guarda signos vitales en el documento del ingreso
        var rCu07 = await enfermeria.PostAsJsonAsync(
            "/api/triage/signos-vitales",
            new RegistrarSignosVitalesCommand(ingreso.Folio, 145, 92, 118, 24, 37.4m, 92, 135, 9, 14, "Signos reales en MongoDB"));
        Assert.Equal(HttpStatusCode.Created, rCu07.StatusCode);

        // 5. CU08 (Rojo) -> genera UidTriage, activa alerta roja y pasa a Reanimación
        var rCu08 = await enfermeria.PostAsJsonAsync(
            "/api/triage/clasificar",
            new ClasificarPrioridadCommand(ingreso.Folio, PrioridadTriage.Rojo, "Sospecha de síndrome coronario agudo"));
        Assert.Equal(HttpStatusCode.OK, rCu08.StatusCode);
        var triage = await rCu08.Content.ReadFromJsonAsync<ClasificarPrioridadResponse>(JsonOpciones);
        Assert.NotNull(triage);
        Assert.True(triage.AlertaRojaActiva);
        Assert.NotEqual(Guid.Empty, triage.UidTriage);

        // 6. CU09 -> confirma/asigna consultorio
        var rCu09 = await enfermeria.PostAsJsonAsync(
            "/api/triage/asignar-consultorio",
            new AsignarPacienteAConsultorioCommand(ingreso.Folio));
        Assert.Equal(HttpStatusCode.OK, rCu09.StatusCode);

        // 7. CU10 -> consulta tablero real desde MongoDB
        var rCu10 = await enfermeria.GetAsync("/api/triage/tablero");
        Assert.Equal(HttpStatusCode.OK, rCu10.StatusCode);
        var tablero = await rCu10.Content.ReadFromJsonAsync<List<PacienteTableroDto>>(JsonOpciones);
        Assert.NotNull(tablero);
        Assert.Contains(tablero, p => p.Folio == ingreso.Folio && p.UidTriageActual == triage.UidTriage);

        // 8. Pieza común solicitudes_externas -> prueba idempotencia real en MongoDB
        using var scope = factory.Services.CreateScope();
        var solRepo = scope.ServiceProvider.GetRequiredService<ISolicitudExternaRepositorio>();

        var uidOrigen = Guid.NewGuid();
        var registro1 = await solRepo.ObtenerOCrearAntesDeEnviarAsync(new SolicitudExternaRegistro
        {
            Modulo = DepartamentoExterno.BancoDeSangre,
            UidOrigen = uidOrigen,
            PacienteUuid = pacienteVigente,
            FolioIngreso = ingreso.Folio,
            UidTriage = triage.UidTriage
        });

        // Reintento con el mismo UidOrigen -> debe devolver exactamente el mismo documento sin duplicar
        var registroReintento = await solRepo.ObtenerOCrearAntesDeEnviarAsync(new SolicitudExternaRegistro
        {
            Modulo = DepartamentoExterno.BancoDeSangre,
            UidOrigen = uidOrigen,
            PacienteUuid = pacienteVigente,
            FolioIngreso = ingreso.Folio,
            UidTriage = triage.UidTriage
        });

        Assert.Equal(registro1.Id, registroReintento.Id);

        await solRepo.RegistrarResultadoEnvioAsync(
            registro1.Id,
            "BS-REAL-001",
            EstadoSolicitudExternaRegistro.Enviada,
            "recibida",
            null,
            DateTimeOffset.UtcNow);

        await solRepo.ActualizarConsultaEstadoAsync(
            registro1.Id,
            EstadoSolicitudExternaRegistro.Atendida,
            "entregada",
            DateTimeOffset.UtcNow);

        var leida = await solRepo.ObtenerPorUidOrigenAsync(DepartamentoExterno.BancoDeSangre, uidOrigen);
        Assert.NotNull(leida);
        Assert.Equal("BS-REAL-001", leida.FolioExterno);
        Assert.Equal(EstadoSolicitudExternaRegistro.Atendida, leida.Estado);
        Assert.Equal(1, leida.Intentos);

        // Validar lecturas en nodos secundarios (SecondaryPreferred) que usarán Persona B (CU23) y Persona C
        var porFolioExterno = await solRepo.ObtenerPorFolioExternoAsync(DepartamentoExterno.BancoDeSangre, "BS-REAL-001");
        Assert.NotNull(porFolioExterno);

        var porIngreso = await solRepo.ListarPorFolioIngresoAsync(ingreso.Folio);
        Assert.Contains(porIngreso, s => s.UidOrigen == uidOrigen);

        var ingresoRepo = scope.ServiceProvider.GetRequiredService<IIngresoUrgenciasRepositorio>();
        var lecturaIngreso = await ingresoRepo.ObtenerPorFolioLecturaAsync(ingreso.Folio);
        Assert.NotNull(lecturaIngreso);
        Assert.Equal(triage.UidTriage, lecturaIngreso.UidTriageActual);

        var notifRepo = scope.ServiceProvider.GetRequiredService<INotificacionTrabajoSocialRepositorio>();
        var notifsRechazo = await notifRepo.ObtenerPorPacienteAsync(pacienteVencido);
        Assert.NotEmpty(notifsRechazo);

        // 9. CU30 (Consulta Externa) contra MongoDB real: 201 primera vez, 200 al reintentar mismo folioReferencia
        var consultaExterna = factory.CrearClienteConRol("svc-ce", RolesUrgencias.Servicio, modulo: "CE");
        var folioRefCe = $"CE-{Guid.NewGuid().ToString("N")[..8].ToUpperInvariant()}";
        var payloadRef = new
        {
            moduloOrigen = "CE",
            folioReferencia = folioRefCe,
            pacienteUuid = pacienteVigente,
            motivo = "Dolor precordial detectado en consulta",
            diagnostico = "Sospecha de angina inestable",
            prioridad = "URGENTE",
            personalUuid = Guid.NewGuid()
        };

        var rRef1 = await consultaExterna.PostAsJsonAsync("/api/externa/v1/referencias", payloadRef);
        Assert.Equal(HttpStatusCode.Created, rRef1.StatusCode);

        var rRef2 = await consultaExterna.PostAsJsonAsync("/api/externa/v1/referencias", payloadRef);
        Assert.Equal(HttpStatusCode.OK, rRef2.StatusCode);

        using var doc1 = JsonDocument.Parse(await rRef1.Content.ReadAsStringAsync());
        using var doc2 = JsonDocument.Parse(await rRef2.Content.ReadAsStringAsync());
        // CU30 responde en data.attributes (acuerdo con Consulta Externa, ver ReferenciasExternasIntegrationTests).
        var folioGenerado = doc1.RootElement.GetProperty("data").GetProperty("attributes").GetProperty("folioSolicitud").GetString();
        Assert.StartsWith("URG-REF-", folioGenerado);
        Assert.Equal(folioGenerado, doc2.RootElement.GetProperty("data").GetProperty("attributes").GetProperty("folioSolicitud").GetString());

        var rGetRef = await consultaExterna.GetAsync($"/api/externa/v1/referencias/{folioGenerado}");
        Assert.Equal(HttpStatusCode.OK, rGetRef.StatusCode);
    }

    private static string ResolverCadenaMongoLocal()
    {
        var explicita = Environment.GetEnvironmentVariable("TEST_MONGODB_CONNECTION");
        if (!string.IsNullOrWhiteSpace(explicita))
        {
            return explicita;
        }

        var user = Environment.GetEnvironmentVariable("MONGO_ROOT_USER");
        var pass = Environment.GetEnvironmentVariable("MONGO_ROOT_PASSWORD");
        if (!string.IsNullOrWhiteSpace(user) && !string.IsNullOrWhiteSpace(pass))
        {
            return $"mongodb://{Uri.EscapeDataString(user)}:{Uri.EscapeDataString(pass)}@127.0.0.1:27017/?directConnection=true&authSource=admin";
        }

        return "mongodb://127.0.0.1:27017/?directConnection=true";
    }

    private static bool MongoLocalAccesible(string connectionString)
    {
        try
        {
            using var tcp = new TcpClient();
            if (!tcp.ConnectAsync("127.0.0.1", 27017).Wait(TimeSpan.FromMilliseconds(400)) || !tcp.Connected)
            {
                return false;
            }

            // Comprueba autenticación real (soporta MongoDB con o sin auth de docker-compose.yml).
            var settings = MongoClientSettings.FromConnectionString(connectionString);
            settings.ConnectTimeout = TimeSpan.FromSeconds(2);
            settings.ServerSelectionTimeout = TimeSpan.FromSeconds(2);
            var client = new MongoClient(settings);
            client.GetDatabase("urgencias_issste").RunCommand<BsonDocument>(new BsonDocument("ping", 1));
            // Intento ligero de lectura para detectar si MongoDB requiere credenciales no configuradas.
            client.GetDatabase("urgencias_issste").ListCollectionNames().FirstOrDefault();
            return true;
        }
        catch
        {
            return false;
        }
    }
}
