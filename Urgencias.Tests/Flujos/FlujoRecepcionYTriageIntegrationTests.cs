using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.Tokens;
using Urgencias.Application.CasosUso.Recepcion.RegistrarIngresoUrgencias;
using Urgencias.Application.CasosUso.Recepcion.RegistrarPacienteNoIdentificado;
using Urgencias.Application.CasosUso.Recepcion.ValidarDerechohabiencia;
using Urgencias.Application.CasosUso.Recepcion.VincularPacienteNoIdentificado;
using Urgencias.Application.CasosUso.Triage.AsignarPacienteAConsultorio;
using Urgencias.Application.CasosUso.Triage.ClasificarPrioridad;
using Urgencias.Application.CasosUso.Triage.ConsultarTableroEspera;
using Urgencias.Application.CasosUso.Triage.RegistrarSignosVitales;
using Urgencias.Application.Repositorios;
using Urgencias.Domain.Constantes;
using Urgencias.Domain.Entidades;
using Urgencias.Domain.Enums;
using Xunit;

namespace Urgencias.Tests.Flujos;

/// <summary>
/// Prueba de flujo completo de punta a punta de todos los endpoints de Persona A (CU01–CU10)
/// a través de los controladores HTTP reales, MediatR, Behaviors y JWT.
/// </summary>
public sealed class FlujoRecepcionYTriageIntegrationTests
{
    private static readonly JsonSerializerOptions JsonOpciones = new(JsonSerializerDefaults.Web);

    private sealed class RepositorioValidacionesMemoria : IValidacionDerechohabienciaRepositorio
    {
        private readonly List<ValidacionDerechohabiencia> _datos = [];
        public Task GuardarAsync(ValidacionDerechohabiencia validacion, CancellationToken cancellationToken = default)
        {
            _datos.Add(validacion);
            return Task.CompletedTask;
        }
        public Task<ValidacionDerechohabiencia?> ObtenerUltimaPorPacienteAsync(Guid pacienteUuid, CancellationToken cancellationToken = default) =>
            Task.FromResult(_datos.Where(d => d.PacienteUuid == pacienteUuid).OrderByDescending(d => d.FechaValidacionUtc).FirstOrDefault());
    }

    private sealed class RepositorioNotificacionesMemoria : INotificacionTrabajoSocialRepositorio
    {
        private readonly List<NotificacionTrabajoSocial> _datos = [];
        public Task GuardarAsync(NotificacionTrabajoSocial notificacion, CancellationToken cancellationToken = default)
        {
            _datos.Add(notificacion);
            return Task.CompletedTask;
        }
        public Task<IReadOnlyList<NotificacionTrabajoSocial>> ObtenerPorPacienteAsync(Guid pacienteUuid, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<NotificacionTrabajoSocial>>(_datos.Where(d => d.PacienteUuid == pacienteUuid).ToList());
    }

    private sealed class RepositorioIngresosMemoria : IIngresoUrgenciasRepositorio
    {
        private readonly List<IngresoUrgencias> _datos = [];
        public Task GuardarAsync(IngresoUrgencias ingreso, CancellationToken cancellationToken = default)
        {
            _datos.Add(ingreso);
            return Task.CompletedTask;
        }
        public Task ActualizarAsync(IngresoUrgencias ingreso, CancellationToken cancellationToken = default)
        {
            var idx = _datos.FindIndex(i => i.Id == ingreso.Id);
            if (idx >= 0) _datos[idx] = ingreso;
            return Task.CompletedTask;
        }
        public Task<bool> ExisteIngresoActivoPorPacienteAsync(Guid pacienteUuid, CancellationToken cancellationToken = default) =>
            Task.FromResult(_datos.Any(i => i.PacienteUuid == pacienteUuid && i.EstaActivo));
        public Task<IngresoUrgencias?> ObtenerPorFolioAsync(string folio, CancellationToken cancellationToken = default) =>
            Task.FromResult(_datos.FirstOrDefault(i => i.Folio == folio));
        public Task<IngresoUrgencias?> ObtenerPorFolioLecturaAsync(string folio, CancellationToken cancellationToken = default) =>
            ObtenerPorFolioAsync(folio, cancellationToken);
        public Task<IReadOnlyList<IngresoUrgencias>> ListarActivosAsync(EstadoIngresoUrgencias? estado = null, CancellationToken cancellationToken = default)
        {
            var q = _datos.Where(i => i.EstaActivo);
            if (estado.HasValue) q = q.Where(i => i.Estado == estado.Value);
            return Task.FromResult<IReadOnlyList<IngresoUrgencias>>(q.ToList());
        }
        public Task<IReadOnlyDictionary<string, int>> ContarActivosPorConsultorioAsync(CancellationToken cancellationToken = default)
        {
            IReadOnlyDictionary<string, int> dict = _datos
                .Where(i => i.EstaActivo && !string.IsNullOrWhiteSpace(i.ConsultorioAsignadoId))
                .GroupBy(i => i.ConsultorioAsignadoId!, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.Count(), StringComparer.OrdinalIgnoreCase);
            return Task.FromResult(dict);
        }
    }

    private sealed class RepositorioSolicitudesMemoria : ISolicitudExternaRepositorio
    {
        private readonly List<SolicitudExternaRegistro> _datos = [];
        public Task<SolicitudExternaRegistro> ObtenerOCrearAntesDeEnviarAsync(SolicitudExternaRegistro registro, CancellationToken cancellationToken = default)
        {
            var ex = _datos.FirstOrDefault(s => s.Modulo == registro.Modulo && s.UidOrigen == registro.UidOrigen);
            if (ex is not null) return Task.FromResult(ex);
            _datos.Add(registro);
            return Task.FromResult(registro);
        }
        public Task RegistrarResultadoEnvioAsync(Guid id, string? folioExterno, EstadoSolicitudExternaRegistro nuevoEstado, string? estadoExternoOriginal, string? ultimoError, DateTimeOffset fechaIntentoUtc, CancellationToken cancellationToken = default)
        {
            var item = _datos.FirstOrDefault(s => s.Id == id);
            if (item is not null) { item.FolioExterno = folioExterno ?? item.FolioExterno; item.Estado = nuevoEstado; item.Intentos++; }
            return Task.CompletedTask;
        }
        public Task ActualizarConsultaEstadoAsync(Guid id, EstadoSolicitudExternaRegistro nuevoEstado, string? estadoExternoOriginal, DateTimeOffset fechaConsultaUtc, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task<SolicitudExternaRegistro?> ObtenerPorUidOrigenAsync(DepartamentoExterno modulo, Guid uidOrigen, CancellationToken cancellationToken = default) => Task.FromResult(_datos.FirstOrDefault(s => s.Modulo == modulo && s.UidOrigen == uidOrigen));
        public Task<SolicitudExternaRegistro?> ObtenerPorFolioExternoAsync(DepartamentoExterno modulo, string folioExterno, CancellationToken cancellationToken = default) => Task.FromResult(_datos.FirstOrDefault(s => s.Modulo == modulo && s.FolioExterno == folioExterno));
        public Task<IReadOnlyList<SolicitudExternaRegistro>> ListarPorFolioIngresoAsync(string folioIngreso, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<SolicitudExternaRegistro>>(_datos.Where(s => s.FolioIngreso == folioIngreso).ToList());
    }

    private sealed class FlujoWebFactory : WebApplicationFactory<Program>
    {
        private readonly string _signingKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48));

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development");
            builder.ConfigureAppConfiguration((_, config) =>
            {
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Jwt:Issuer"] = "hospital-seguridad",
                    ["Jwt:Audience"] = "hospital-api",
                    ["Jwt:SigningKey"] = _signingKey,
                    ["Jwt:RequireHttpsMetadata"] = "false"
                });
            });

            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IValidacionDerechohabienciaRepositorio>();
                services.RemoveAll<INotificacionTrabajoSocialRepositorio>();
                services.RemoveAll<IIngresoUrgenciasRepositorio>();
                services.RemoveAll<ISolicitudExternaRepositorio>();

                services.AddSingleton<IValidacionDerechohabienciaRepositorio, RepositorioValidacionesMemoria>();
                services.AddSingleton<INotificacionTrabajoSocialRepositorio, RepositorioNotificacionesMemoria>();
                services.AddSingleton<IIngresoUrgenciasRepositorio, RepositorioIngresosMemoria>();
                services.AddSingleton<ISolicitudExternaRepositorio, RepositorioSolicitudesMemoria>();
            });
        }

        public HttpClient CrearClienteConRol(string usuarioId, string rol)
        {
            var client = CreateClient();
            var creds = new SigningCredentials(
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_signingKey)),
                SecurityAlgorithms.HmacSha256);

            var token = new JwtSecurityToken(
                issuer: "hospital-seguridad",
                audience: "hospital-api",
                claims: [new Claim(JwtRegisteredClaimNames.Sub, usuarioId), new Claim("rol", rol), new Claim("personalUuid", Guid.NewGuid().ToString("D"))],
                notBefore: DateTime.UtcNow.AddMinutes(-2),
                expires: DateTime.UtcNow.AddMinutes(15),
                signingCredentials: creds);

            client.DefaultRequestHeaders.Authorization =
                new AuthenticationHeaderValue("Bearer", new JwtSecurityTokenHandler().WriteToken(token));

            return client;
        }
    }

    [Fact]
    public async Task FlujoCompleto_CU02_A_CU10_FuncionaDePuntaAPunta()
    {
        using var factory = new FlujoWebFactory();
        var recepcion = factory.CrearClienteConRol("rec-01", RolesUrgencias.Recepcionista);
        var enfermeria = factory.CrearClienteConRol("enf-01", RolesUrgencias.Enfermeria);

        // 1. CU02 (Vigente) -> 200 OK
        var pacienteId = Guid.Parse("22222222-aaaa-bbbb-cccc-1234567890ab");
        var respCu02 = await recepcion.PostAsJsonAsync(
            "/api/recepcion/derechohabiencia/validar",
            new ValidarDerechohabienciaCommand(pacienteId));
        Assert.Equal(HttpStatusCode.OK, respCu02.StatusCode);

        // 2. CU02 (Vencido -> dispara CU06) -> 422 UnprocessableEntity
        var pacienteVencido = Guid.Parse("11111111-aaaa-bbbb-cccc-1234567890ab");
        var respRechazo = await recepcion.PostAsJsonAsync(
            "/api/recepcion/derechohabiencia/validar",
            new ValidarDerechohabienciaCommand(pacienteVencido));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, respRechazo.StatusCode);

        // 3. CU03 (Registrar ingreso) -> 201 Created
        var respCu03 = await recepcion.PostAsJsonAsync(
            "/api/recepcion/ingresos",
            new RegistrarIngresoUrgenciasCommand(
                pacienteId,
                "Dolor torácico intenso",
                FormaLlegada.Ambulancia,
                TipoDerechohabiente.Trabajador,
                ResponsableNombre: "Familiar Directo"));
        Assert.Equal(HttpStatusCode.Created, respCu03.StatusCode);
        var ingreso = await respCu03.Content.ReadFromJsonAsync<RegistrarIngresoUrgenciasResponse>(JsonOpciones);
        Assert.NotNull(ingreso);
        Assert.True(ingreso.EstaEmbarazada);

        // 3b. CU03 duplicado -> 409 Conflict
        var respDuplicado = await recepcion.PostAsJsonAsync(
            "/api/recepcion/ingresos",
            new RegistrarIngresoUrgenciasCommand(
                pacienteId, "Segundo intento", FormaLlegada.PropioPie, TipoDerechohabiente.Trabajador));
        Assert.Equal(HttpStatusCode.Conflict, respDuplicado.StatusCode);

        // 4. CU04 (No identificado) -> 201 Created
        var respCu04 = await recepcion.PostAsJsonAsync(
            "/api/recepcion/ingresos/no-identificado",
            new RegistrarPacienteNoIdentificadoCommand(
                "Accidente en vía pública",
                "Masculino aprox 40 años, playera blanca",
                FormaLlegada.Ambulancia,
                "M",
                40));
        Assert.Equal(HttpStatusCode.Created, respCu04.StatusCode);
        var noId = await respCu04.Content.ReadFromJsonAsync<RegistrarPacienteNoIdentificadoResponse>(JsonOpciones);
        Assert.NotNull(noId);

        // 5. CU05 (Vincular paciente no identificado) -> 200 OK
        var pacienteReal = Guid.Parse("33333333-aaaa-bbbb-cccc-1234567890ab");
        var respCu05 = await recepcion.PutAsJsonAsync(
            $"/api/recepcion/ingresos/{noId.FolioProvisional}/vincular",
            new { pacienteUuidReal = pacienteReal, tipoDerechohabiente = TipoDerechohabiente.Pensionado });
        Assert.Equal(HttpStatusCode.OK, respCu05.StatusCode);
        var vinculado = await respCu05.Content.ReadFromJsonAsync<VincularPacienteNoIdentificadoResponse>(JsonOpciones);
        Assert.True(vinculado!.DerechohabienciaVigente);

        // 6. CU07 (Signos vitales) -> 201 Created
        var respCu07 = await enfermeria.PostAsJsonAsync(
            "/api/triage/signos-vitales",
            new RegistrarSignosVitalesCommand(ingreso.Folio, 130, 85, 110, 22, 37.2m, 94, 120, 8, 15));
        Assert.Equal(HttpStatusCode.Created, respCu07.StatusCode);

        // 7. CU08 (Clasificar prioridad -> Amarillo) -> 200 OK con UidTriage
        var respCu08 = await enfermeria.PostAsJsonAsync(
            "/api/triage/clasificar",
            new ClasificarPrioridadCommand(ingreso.Folio, PrioridadTriage.Amarillo, "Requiere valoración pronta"));
        Assert.Equal(HttpStatusCode.OK, respCu08.StatusCode);
        var triage = await respCu08.Content.ReadFromJsonAsync<ClasificarPrioridadResponse>(JsonOpciones);
        Assert.NotEqual(Guid.Empty, triage!.UidTriage);

        // 8. CU09 (Asignar consultorio automático) -> 200 OK
        var respCu09 = await enfermeria.PostAsJsonAsync(
            "/api/triage/asignar-consultorio",
            new AsignarPacienteAConsultorioCommand(ingreso.Folio));
        Assert.Equal(HttpStatusCode.OK, respCu09.StatusCode);
        var asignacion = await respCu09.Content.ReadFromJsonAsync<AsignarPacienteAConsultorioResponse>(JsonOpciones);
        Assert.False(string.IsNullOrWhiteSpace(asignacion!.ConsultorioId));

        // 9. CU10 (Consultar tablero de espera) -> 200 OK con los 2 ingresos activos ordenados
        var respCu10 = await enfermeria.GetAsync("/api/triage/tablero");
        Assert.Equal(HttpStatusCode.OK, respCu10.StatusCode);
        var tablero = await respCu10.Content.ReadFromJsonAsync<List<PacienteTableroDto>>(JsonOpciones);
        Assert.NotNull(tablero);
        Assert.Equal(2, tablero.Count);
        Assert.Equal(ingreso.Folio, tablero[0].Folio);

        // 10. CU06 directo + mapeos de error en controladores (404 / 422 / 400)
        var respCu06 = await recepcion.PostAsJsonAsync(
            "/api/recepcion/notificaciones-trabajo-social",
            new { tipo = TipoNotificacionTrabajoSocial.PacienteVulnerable, pacienteUuid = pacienteId, folioIngreso = ingreso.Folio, motivo = "Adulto mayor solo" });
        Assert.Equal(HttpStatusCode.Created, respCu06.StatusCode);

        var respVinc404 = await recepcion.PutAsJsonAsync(
            "/api/recepcion/ingresos/NO-EXISTE/vincular",
            new { pacienteUuidReal = Guid.NewGuid(), tipoDerechohabiente = TipoDerechohabiente.Trabajador });
        Assert.Equal(HttpStatusCode.NotFound, respVinc404.StatusCode);

        var respSignos404 = await enfermeria.PostAsJsonAsync(
            "/api/triage/signos-vitales",
            new RegistrarSignosVitalesCommand("NO-EXISTE", 120, 80, 75, 16, 36.5m, 98, 95, 2, 15));
        Assert.Equal(HttpStatusCode.NotFound, respSignos404.StatusCode);

        var respTriage404 = await enfermeria.PostAsJsonAsync(
            "/api/triage/clasificar",
            new ClasificarPrioridadCommand("NO-EXISTE", PrioridadTriage.Verde, "Prueba 404"));
        Assert.Equal(HttpStatusCode.NotFound, respTriage404.StatusCode);

        var respAsig404 = await enfermeria.PostAsJsonAsync(
            "/api/triage/asignar-consultorio",
            new AsignarPacienteAConsultorioCommand("NO-EXISTE"));
        Assert.Equal(HttpStatusCode.NotFound, respAsig404.StatusCode);

        var respAsigSinTriage = await enfermeria.PostAsJsonAsync(
            "/api/triage/asignar-consultorio",
            new AsignarPacienteAConsultorioCommand(noId.FolioProvisional));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, respAsigSinTriage.StatusCode);
    }
}
