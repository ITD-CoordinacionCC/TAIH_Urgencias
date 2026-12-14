using System.Net;
using System.Text.RegularExpressions;
using MediatR;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NSubstitute;
using Urgencias.Application.CasosUso.Atencion.ConsultarHistorialAtencion;
using Urgencias.Application.CasosUso.Egreso.ConsultarReporteAtencion;
using Urgencias.Application.CasosUso.Egreso.ReenviarReporteAtencion;
using Urgencias.Application.CasosUso.Recepcion.RegistrarIngresoUrgencias;
using Urgencias.Application.CasosUso.Recepcion.RegistrarPacienteNoIdentificado;
using Urgencias.Application.CasosUso.Recepcion.ValidarDerechohabiencia;
using Urgencias.Application.CasosUso.SolicitudesExternas.ActualizarEstadoSolicitudes;
using Urgencias.Application.CasosUso.Traslado.ConsultarSolicitudCirugia;
using Urgencias.Application.CasosUso.Traslado.ConsultarSolicitudPiso;
using Urgencias.Application.CasosUso.Triage.AsignarPacienteAConsultorio;
using Urgencias.Application.CasosUso.Triage.ClasificarPrioridad;
using Urgencias.Application.CasosUso.Triage.RegistrarSignosVitales;
using Urgencias.Application.Comun;
using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Application.Repositorios;
using Urgencias.Domain.Constantes;
using Urgencias.Domain.Entidades;
using Urgencias.Domain.Enums;
using Xunit;
using H = Urgencias.Application.CasosUso.Atencion.ConsultarHistorialAtencion.ConsultarHistorialAtencionHandler;

namespace Urgencias.Tests.Front;

/// <summary>
/// Pinta las vistas del front (Persona C) con datos completos y con datos mínimos para recorrer
/// cada rama de los .cshtml: Historial, Reporte, Solicitudes, Estado de Quirófano/Piso, Registrar y Triage.
/// MediatR se sustituye y responde según el folio que se consulta.
/// </summary>
public sealed partial class VistasFrontRenderTests : IClassFixture<VistasFrontRenderTests.FactoryVistas>
{
    private static readonly Guid PacientePermitido = Guid.Parse("11111111-2222-4333-8444-555555555555");
    private static readonly Guid PacienteVencido = Guid.Parse("66666666-7777-4888-9999-000000000000");
    private static readonly DateTimeOffset Hace1h = DateTimeOffset.UtcNow.AddHours(-1);

    private readonly FactoryVistas _factory;

    public VistasFrontRenderTests(FactoryVistas factory)
    {
        _factory = factory;
    }

    public sealed class FactoryVistas : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development");
            builder.ConfigureAppConfiguration((_, config) =>
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Jwt:Issuer"] = "hospital-seguridad",
                    ["Jwt:Audience"] = "hospital-api",
                    ["Jwt:SigningKey"] = Convert.ToBase64String(new byte[48]),
                    ["Jwt:RequireHttpsMetadata"] = "false",
                    ["SeguridadApi:RateLimiting:PermitLimit"] = "1000",
                    ["SeguridadApi:RateLimiting:WindowSeconds"] = "60"
                }));

            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IIngresoUrgenciasRepositorio>();
                var repo = Substitute.For<IIngresoUrgenciasRepositorio>();
                repo.ListarActivosAsync(Arg.Any<EstadoIngresoUrgencias?>(), Arg.Any<CancellationToken>())
                    .Returns(new List<IngresoUrgencias>());
                services.AddSingleton(repo);

                services.RemoveAll<ISender>();
                services.AddSingleton(CrearSender());
            });
        }
    }

    // ------------------------------------------------------------------
    // Respuestas simuladas según el folio
    // ------------------------------------------------------------------

    private static ISender CrearSender()
    {
        var sender = Substitute.For<ISender>();
        Responder<ConsultarHistorialAtencionQuery, HistorialAtencionDto>(sender, q => Historial(q.Folio));
        Responder<ConsultarReporteAtencionQuery, ReporteAtencionConEnvioDto>(sender, q => Reporte(q.Folio));
        Responder<ReenviarReporteAtencionCommand, ReenviarReporteAtencionResponse>(sender, c => Resultado<ReenviarReporteAtencionResponse>.Ok(
            c.Folio.EndsWith("PENDIENTE", StringComparison.Ordinal)
                ? new ReenviarReporteAtencionResponse(c.Folio, "ENVIADO", "EXP-2026-77", null)
                : new ReenviarReporteAtencionResponse(c.Folio, "PENDIENTE_ENVIO", null, "Expediente sigue sin responder")));
        Responder<ActualizarEstadoSolicitudesCommand, EstadoSolicitudesResponse>(sender, c => Solicitudes(c.Folio));
        Responder<ConsultarSolicitudCirugiaQuery, EstadoSolicitudCirugiaDto>(sender, q => Cirugia(q.FolioSolicitud));
        Responder<ConsultarSolicitudPisoQuery, EstadoSolicitudIngresoPisoDto>(sender, q => Piso(q.FolioSolicitud));
        Responder<ValidarDerechohabienciaCommand, ValidarDerechohabienciaResponse>(sender, c => Resultado<ValidarDerechohabienciaResponse>.Ok(
            c.PacienteUuid == PacientePermitido
                ? new ValidarDerechohabienciaResponse(Guid.NewGuid(), c.PacienteUuid, EstadoDerechohabiencia.Vigente, true, "Trabajador", null, null, DateTimeOffset.UtcNow)
                : new ValidarDerechohabienciaResponse(Guid.NewGuid(), c.PacienteUuid, EstadoDerechohabiencia.Vencido, false, null, "Vigencia vencida", "TS-AVISO-9", DateTimeOffset.UtcNow)));
        Responder<RegistrarIngresoUrgenciasCommand, RegistrarIngresoUrgenciasResponse>(sender, c => Resultado<RegistrarIngresoUrgenciasResponse>.Ok(
            new RegistrarIngresoUrgenciasResponse(Guid.NewGuid(), "URG-REG-00000001", c.PacienteUuid, "Paciente Registrado", 52, null,
                EstadoIngresoUrgencias.EnEsperaDeTriage, DateTimeOffset.UtcNow, "TS-SIN-RESP-1")));
        Responder<RegistrarPacienteNoIdentificadoCommand, RegistrarPacienteNoIdentificadoResponse>(sender, _ => Resultado<RegistrarPacienteNoIdentificadoResponse>.Ok(
            new RegistrarPacienteNoIdentificadoResponse(Guid.NewGuid(), "URG-PROV-00000001", Guid.NewGuid(),
                EstadoIngresoUrgencias.EnEsperaDeTriage, DateTimeOffset.UtcNow, "TS-NI-1")));
        Responder<RegistrarSignosVitalesCommand, RegistrarSignosVitalesResponse>(sender, c => Resultado<RegistrarSignosVitalesResponse>.Ok(
            new RegistrarSignosVitalesResponse(Guid.NewGuid(), c.Folio, 2, DateTimeOffset.UtcNow)));
        Responder<ClasificarPrioridadCommand, ClasificarPrioridadResponse>(sender, c =>
        {
            var reclasifica = c.Folio.EndsWith("RECLASIF", StringComparison.Ordinal);
            return Resultado<ClasificarPrioridadResponse>.Ok(new ClasificarPrioridadResponse(
                c.Folio, Guid.NewGuid(), reclasifica ? PrioridadTriage.Rojo : PrioridadTriage.Verde,
                reclasifica ? PrioridadTriage.Amarillo : null, reclasifica, reclasifica, EstadoIngresoUrgencias.EnEsperaDeAtencion,
                reclasifica ? "REANIMACION" : null, reclasifica ? "Sala de reanimación" : null, reclasifica ? "Dra. Reanimación" : null,
                reclasifica ? 2 : 1, DateTimeOffset.UtcNow));
        });
        Responder<AsignarPacienteAConsultorioCommand, AsignarPacienteAConsultorioResponse>(sender, c => Resultado<AsignarPacienteAConsultorioResponse>.Ok(
            new AsignarPacienteAConsultorioResponse(c.Folio, PrioridadTriage.Verde, "C3", "Consultorio Tres", "Adultos", "M3", "Dr. Tres", 4, 10, 40)));
        AgregarRespuestasTanda3(sender);
        AgregarRespuestasTanda5(sender);
        AgregarRespuestasValoracion(sender);
        return sender;
    }

    private static void Responder<TSolicitud, T>(ISender sender, Func<TSolicitud, Resultado<T>> respuesta)
        where TSolicitud : IRequest<Resultado<T>> =>
        sender.Send(Arg.Any<IRequest<Resultado<T>>>(), Arg.Any<CancellationToken>())
            .Returns(ci => Task.FromResult(respuesta((TSolicitud)ci[0])));

    private static Resultado<T> FolioInexistente<T>() =>
        Resultado<T>.Fallo("FOLIO_NO_ENCONTRADO", "No existe el folio solicitado.");

    private static Resultado<HistorialAtencionDto> Historial(string folio) => folio switch
    {
        "URG-HIST-COMPLETO" => Resultado<HistorialAtencionDto>.Ok(new HistorialAtencionDto(
            folio, Guid.NewGuid(), "Paciente Completo", true, 40, "Dolor torácico", EstadoIngresoUrgencias.EnAtencion,
            PrioridadTriage.Rojo, "Consultorio 1", "Dra. Medina", Hace1h,
            [
                new EventoHistorialDto(Hace1h, H.EventoLlegada, "Llegada", "Ambulancia", "Recepción"),
                new EventoHistorialDto(Hace1h, H.EventoSignos, "Signos", "TA 120/80", null),
                new EventoHistorialDto(Hace1h, H.EventoTriage, "Triage", null, "Enfermera"),
                new EventoHistorialDto(Hace1h, H.EventoValoracion, "Valoración", null, null),
                new EventoHistorialDto(Hace1h, H.EventoDiagnostico, "Diagnóstico", "I21.9", "Dra. Medina"),
                new EventoHistorialDto(Hace1h, H.EventoNotaInicial, "Nota inicial", "Plan", "Dra. Medina"),
                new EventoHistorialDto(Hace1h, H.EventoNotaEvolucion, "Evolución", "Mejora", "Dra. Medina"),
                new EventoHistorialDto(Hace1h, H.EventoManiobra, "Maniobra", "RCP", null),
                new EventoHistorialDto(Hace1h, H.EventoProcedimiento, "Procedimiento", "Sonda", null),
                new EventoHistorialDto(Hace1h, H.EventoSangre, "Sangre", "2 CE", null),
                new EventoHistorialDto(Hace1h, H.EventoEgreso, "Egreso", null, null),
                new EventoHistorialDto(Hace1h, "EVENTO_NUEVO", "Evento sin etiqueta", "   ", "  ")
            ])),
        "URG-HIST-EGRESADO" => Resultado<HistorialAtencionDto>.Ok(new HistorialAtencionDto(
            folio, Guid.NewGuid(), "Paciente Egresado", false, null, "Fiebre", EstadoIngresoUrgencias.Egresado,
            null, "Consultorio 2", null, Hace1h, [])),
        "URG-HIST-SINCONSULTORIO" => Resultado<HistorialAtencionDto>.Ok(new HistorialAtencionDto(
            folio, Guid.NewGuid(), "Paciente En Espera", false, 30, "Tos", EstadoIngresoUrgencias.EnEsperaDeTriage,
            null, null, null, Hace1h, [])),
        _ => FolioInexistente<HistorialAtencionDto>()
    };

    private static Resultado<ReporteAtencionConEnvioDto> Reporte(string folio)
    {
        var completo = folio.EndsWith("RECHAZADO", StringComparison.Ordinal);
        if (!folio.StartsWith("URG-REP-", StringComparison.Ordinal))
        {
            return FolioInexistente<ReporteAtencionConEnvioDto>();
        }

        var reporte = new ReporteAtencionUrgencias(
            Guid.NewGuid(), folio, Guid.NewGuid(), Guid.NewGuid(), Hace1h.AddHours(-3), Hace1h, "Dolor abdominal",
            completo ? "NARANJA" : null,
            completo ? "Defuncion" : "AltaDomicilio",
            completo ? [new DiagnosticoContrato("K35.8", "Apendicitis aguda", "PRINCIPAL", "CONFIRMADO")] : [],
            completo ? new SignosVitalesReporte(120, 80, 90, 18, 37.8m, 96, 110, 15, 4, Hace1h) : null,
            completo ? new NotaInicialReporte("Interrogatorio", "Exploración", null, null, "Plan", "Bueno", Hace1h) : null,
            completo ? [new NotaEvolucionReporte("Evolución", null, "Plan", "Bueno", Hace1h)] : [],
            completo ? [new ProcedimientoReporte("SONDA", "Sonda nasogástrica", Hace1h)] : [],
            completo ? "Reposo y dieta blanda" : "  ",
            completo ? "HGZ 1" : null,
            completo ? "REF-001" : null,
            completo ? new DefuncionReporte(Hace1h, "I46.9", "Paro cardiaco", null, "Sin respuesta a RCP") : null);

        var estado = folio switch
        {
            _ when folio.EndsWith("ENVIADO", StringComparison.Ordinal) && !completo => "ENVIADO",
            _ when completo => "RECHAZADO",
            _ => "PENDIENTE_ENVIO"
        };

        return Resultado<ReporteAtencionConEnvioDto>.Ok(new ReporteAtencionConEnvioDto(
            reporte, "Paciente Reporte", "Dr. Egreso", estado,
            estado == "ENVIADO" ? "EXP-2026-10" : null,
            completo ? "Expediente rechazó el documento" : null,
            estado == "ENVIADO" ? Hace1h : null));
    }

    private static Resultado<EstadoSolicitudesResponse> Solicitudes(string folio) => folio switch
    {
        "URG-SOL-VARIAS" => Resultado<EstadoSolicitudesResponse>.Ok(new EstadoSolicitudesResponse(folio,
        [
            new SolicitudExternaEstadoDto(DepartamentoExterno.BancoDeSangre, "2 concentrados", "BS-1", "SURTIDA", EstadoSolicitud.Atendida, "Listo", true, true, Hace1h, DateTimeOffset.UtcNow),
            new SolicitudExternaEstadoDto(DepartamentoExterno.Imagenologia, "Rx tórax", null, "EN_PROCESO", EstadoSolicitud.Aceptada, null, true, false, Hace1h, null),
            new SolicitudExternaEstadoDto(DepartamentoExterno.Almacen, "Gasas", "ALM-1", "RECHAZADA", EstadoSolicitud.Rechazada, "Sin existencia", true, true, Hace1h, DateTimeOffset.UtcNow),
            new SolicitudExternaEstadoDto(DepartamentoExterno.Farmacia, "Paracetamol", null, "PENDIENTE", EstadoSolicitud.Pendiente, null, true, true, Hace1h, null),
            new SolicitudExternaEstadoDto(DepartamentoExterno.Quirofano, "Apendicectomía", "QX-1", "SOLICITADA", EstadoSolicitud.Pendiente, null, false, true, Hace1h, null)
        ], ["Farmacia no respondió; se muestra el último estado conocido."])),
        "URG-SOL-VACIO" => Resultado<EstadoSolicitudesResponse>.Ok(new EstadoSolicitudesResponse(folio, [], [])),
        _ => FolioInexistente<EstadoSolicitudesResponse>()
    };

    private static Resultado<EstadoSolicitudCirugiaDto> Cirugia(string folio) => folio switch
    {
        "QX-PROGRAMADA" => Resultado<EstadoSolicitudCirugiaDto>.Ok(new EstadoSolicitudCirugiaDto(folio, "URG-1", "PROGRAMADA", null,
            new CirugiaProgramadaDto("QX-CIR-1", "PROGRAMADA", "SALA-2", new DateTime(2026, 12, 13, 8, 0, 0, DateTimeKind.Unspecified), new DateTime(2026, 12, 13, 9, 30, 0, DateTimeKind.Unspecified)))),
        "QX-RECHAZADA" => Resultado<EstadoSolicitudCirugiaDto>.Ok(new EstadoSolicitudCirugiaDto(folio, null, "RECHAZADA", "Sin anestesiólogo", null)),
        "QX-SOLICITADA" => Resultado<EstadoSolicitudCirugiaDto>.Ok(new EstadoSolicitudCirugiaDto(folio, "  ", "SOLICITADA", "  ",
            new CirugiaProgramadaDto("QX-CIR-2", "POR_PROGRAMAR", null, null, null))),
        _ => Resultado<EstadoSolicitudCirugiaDto>.Fallo("SOLICITUD_QUIROFANO_NO_ENCONTRADA", "No existe la solicitud.")
    };

    private static Resultado<EstadoSolicitudIngresoPisoDto> Piso(string folio) => folio switch
    {
        "PH-ASIGNADA" => Resultado<EstadoSolicitudIngresoPisoDto>.Ok(new EstadoSolicitudIngresoPisoDto(folio, "URG-1", "ASIGNADA", null,
            new CamaAsignadaDto("H2-A", "Medicina interna", null))),
        "PH-RECHAZADA" => Resultado<EstadoSolicitudIngresoPisoDto>.Ok(new EstadoSolicitudIngresoPisoDto(folio, null, "RECHAZADA", "Sin camas", null)),
        "PH-PENDIENTE" => Resultado<EstadoSolicitudIngresoPisoDto>.Ok(new EstadoSolicitudIngresoPisoDto(folio, "URG-2", "PENDIENTE", null,
            new CamaAsignadaDto("H3-B", null, null))),
        _ => Resultado<EstadoSolicitudIngresoPisoDto>.Fallo("SOLICITUD_PISO_NO_ENCONTRADA", "No existe la solicitud.")
    };

    // ------------------------------------------------------------------
    // Utilidades HTTP
    // ------------------------------------------------------------------

    [GeneratedRegex("name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"")]
    private static partial Regex TokenRegex();

    private static async Task<string> TokenDe(HttpClient client, string url)
    {
        var html = await client.GetStringAsync(url);
        var match = TokenRegex().Match(html);
        Assert.True(match.Success, $"La página {url} debe incluir el token antiforgery.");
        return WebUtility.HtmlDecode(match.Groups[1].Value);
    }

    private async Task<HttpClient> ClienteConSesion(string rol)
    {
        var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var csrf = await TokenDe(client, "/Login");
        var login = await client.PostAsync("/Login?handler=Desarrollo", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["rol"] = rol,
            ["__RequestVerificationToken"] = csrf
        }));
        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
        return client;
    }

    private static async Task<string> Html(HttpClient client, string url)
    {
        var respuesta = await client.GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        return WebUtility.HtmlDecode(await respuesta.Content.ReadAsStringAsync());
    }

    private static async Task<string> Enviar(HttpClient client, string paginaGet, string urlPost, Dictionary<string, string> campos)
    {
        campos["__RequestVerificationToken"] = await TokenDe(client, paginaGet);
        var respuesta = await client.PostAsync(urlPost, new FormUrlEncodedContent(campos));
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        return WebUtility.HtmlDecode(await respuesta.Content.ReadAsStringAsync());
    }

    // ------------------------------------------------------------------
    // Historial (CU28)
    // ------------------------------------------------------------------

    [Fact]
    public async Task Historial_Completo_ComoMedico_MuestraTodosLosEventosYAccionesMedicas()
    {
        var html = await Html(await ClienteConSesion(RolesUrgencias.Medico), "/Atencion/Historial?folio=URG-HIST-COMPLETO");

        Assert.Contains("No identificado", html);
        Assert.Contains("40 años", html);
        Assert.Contains("Prioridad Rojo", html);
        Assert.Contains("Dra. Medina", html);
        foreach (var etiqueta in new[] { "Llegada", "Signos", "Triage", "Valoración", "Diagnóstico", "Nota inicial", "Evolución", "Maniobra", "Procedimiento", "Sangre", "Egreso", "EVENTO_NUEVO" })
        {
            Assert.Contains(etiqueta, html);
        }

        Assert.Contains("Notas médicas", html);
        Assert.Contains("Egresar", html);
        Assert.DoesNotContain("Ver reporte de atención", html);
    }

    [Fact]
    public async Task Historial_ComoEnfermeria_NoMuestraAccionesMedicas()
    {
        var html = await Html(await ClienteConSesion(RolesUrgencias.Enfermeria), "/Atencion/Historial?folio=URG-HIST-COMPLETO");

        Assert.Contains("Paciente Completo", html);
        Assert.DoesNotContain("Notas médicas", html);
    }

    [Fact]
    public async Task Historial_Egresado_OfreceElReporteYNoLasAcciones()
    {
        var html = await Html(await ClienteConSesion(RolesUrgencias.Medico), "/Atencion/Historial?folio=URG-HIST-EGRESADO");

        Assert.Contains("Ver reporte de atención", html);
        Assert.Contains("Consultorio 2", html);
        Assert.DoesNotContain("Notas médicas", html);
    }

    [Fact]
    public async Task Historial_SinConsultorioNiPrioridad_SeMuestraSinEsosDatos()
    {
        var html = await Html(await ClienteConSesion(RolesUrgencias.Medico), "/Atencion/Historial?folio=URG-HIST-SINCONSULTORIO");

        Assert.Contains("Paciente En Espera", html);
        Assert.Contains("30 años", html);
    }

    [Fact]
    public async Task Historial_FolioInexistente_MuestraElError()
    {
        var client = await ClienteConSesion(RolesUrgencias.Medico);

        Assert.Contains("No existe el folio solicitado.", await Html(client, "/Atencion/Historial?folio=URG-NO-EXISTE"));
        Assert.DoesNotContain("Paciente Completo", await Html(client, "/Atencion/Historial"));
    }

    // ------------------------------------------------------------------
    // Reporte de atención (CU29)
    // ------------------------------------------------------------------

    [Fact]
    public async Task Reporte_Enviado_Minimo_MuestraLosVaciosSinBotonDeReenvio()
    {
        var html = await Html(await ClienteConSesion(RolesUrgencias.Medico), "/Egreso/Reporte?folio=URG-REP-ENVIADO");

        Assert.Contains("Expediente: ENVIADO", html);
        Assert.Contains("EXP-2026-10", html);
        Assert.Contains("Sin clasificar", html);
        Assert.Contains("Sin diagnósticos", html);
        Assert.Contains("Sin nota inicial", html);
        Assert.DoesNotContain("Reenviar a Expediente", html);
        Assert.DoesNotContain("Defunción (EXP-8)", html);
    }

    [Fact]
    public async Task Reporte_Rechazado_Completo_MuestraTodoYPermiteReenviar()
    {
        var html = await Html(await ClienteConSesion(RolesUrgencias.Medico), "/Egreso/Reporte?folio=URG-REP-RECHAZADO");

        Assert.Contains("Expediente: RECHAZADO", html);
        Assert.Contains("Expediente rechazó el documento", html);
        Assert.Contains("K35.8", html);
        Assert.Contains("TA 120/80", html);
        Assert.Contains("37.8", html);
        Assert.Contains("Nota inicial", html);
        Assert.Contains("Reposo y dieta blanda", html);
        Assert.Contains("REF-001", html);
        Assert.Contains("I46.9", html);
        Assert.Contains("Reenviar a Expediente", html);
    }

    [Fact]
    public async Task Reporte_ComoEnfermeria_NoPuedeReenviar()
    {
        var html = await Html(await ClienteConSesion(RolesUrgencias.Enfermeria), "/Egreso/Reporte?folio=URG-REP-RECHAZADO");

        Assert.DoesNotContain("Reenviar a Expediente", html);
    }

    [Theory]
    [InlineData("URG-REP-PENDIENTE", "EXP-2026-77", "alert-success")]
    [InlineData("URG-REP-RECHAZADO", "Expediente sigue sin responder", "alert-warning")]
    public async Task Reporte_Reenviar_MuestraElResultado(string folio, string texto, string clase)
    {
        var client = await ClienteConSesion(RolesUrgencias.Medico);

        var html = await Enviar(client, $"/Egreso/Reporte?folio={folio}", "/Egreso/Reporte?handler=Reenviar",
            new Dictionary<string, string> { ["Folio"] = folio });

        Assert.Contains(texto, html);
        Assert.Contains(clase, html);
    }

    [Fact]
    public async Task Reporte_FolioInexistente_MuestraElError()
    {
        var html = await Html(await ClienteConSesion(RolesUrgencias.Medico), "/Egreso/Reporte?folio=URG-OTRO");

        Assert.Contains("No existe el folio solicitado.", html);
    }

    // ------------------------------------------------------------------
    // Solicitudes a otros módulos
    // ------------------------------------------------------------------

    [Fact]
    public async Task Solicitudes_Varias_MuestraCadaModuloEstadoYReintento()
    {
        var client = await ClienteConSesion(RolesUrgencias.Enfermeria);

        var html = await Enviar(client, "/Atencion/Solicitudes", "/Atencion/Solicitudes",
            new Dictionary<string, string> { ["Folio"] = "URG-SOL-VARIAS" });

        Assert.Contains("Farmacia no respondió", html);
        foreach (var modulo in new[] { "Banco de Sangre", "Imagenología", "Almacén", "Farmacia", "Quirofano" })
        {
            Assert.Contains(modulo, html);
        }

        Assert.Contains("text-bg-success", html);
        Assert.Contains("text-bg-primary", html);
        Assert.Contains("text-bg-danger", html);
        Assert.Contains("Último estado conocido", html);
        Assert.Contains("Pendiente de envío", html);
        Assert.Contains("Reintentar", html);
        Assert.Contains("Consultado", html);
    }

    [Fact]
    public async Task Solicitudes_SinSolicitudes_LoAvisa()
    {
        var client = await ClienteConSesion(RolesUrgencias.Medico);

        var html = await Enviar(client, "/Atencion/Solicitudes?folio=URG-SOL-VACIO", "/Atencion/Solicitudes",
            new Dictionary<string, string> { ["Folio"] = "URG-SOL-VACIO" });

        Assert.Contains("no tiene solicitudes a otros módulos", html);
    }

    [Fact]
    public async Task Solicitudes_FolioInexistente_MuestraElError()
    {
        var client = await ClienteConSesion(RolesUrgencias.Medico);

        var html = await Enviar(client, "/Atencion/Solicitudes", "/Atencion/Solicitudes",
            new Dictionary<string, string> { ["Folio"] = "URG-X" });

        Assert.Contains("No existe el folio solicitado.", html);
    }

    [Fact]
    public async Task Solicitudes_GetConFolioEnUrl_CargaAutomaticamente()
    {
        var client = await ClienteConSesion(RolesUrgencias.Medico);

        var html = WebUtility.HtmlDecode(await client.GetStringAsync("/Atencion/Solicitudes?folio=URG-SOL-VARIAS"));

        Assert.Contains("Banco de Sangre", html);
        Assert.Contains("Imagenología", html);
        Assert.Contains("Farmacia", html);
    }

    // ------------------------------------------------------------------
    // Estado en Quirófano y en Piso
    // ------------------------------------------------------------------

    [Theory]
    [InlineData("QX-PROGRAMADA", "SALA-2", "text-bg-success")]
    [InlineData("QX-RECHAZADA", "Aún no programada", "text-bg-danger")]
    [InlineData("QX-SOLICITADA", "Por asignar", "text-bg-secondary")]
    [InlineData("QX-NO-EXISTE", "No existe la solicitud.", "alert-danger")]
    public async Task EstadoQuirofano_PintaCadaCaso(string folio, string texto, string clase)
    {
        var html = await Html(await ClienteConSesion(RolesUrgencias.Medico), $"/Quirofano/Estado?folio={folio}");

        Assert.Contains(texto, html);
        Assert.Contains(clase, html);
    }

    [Theory]
    [InlineData("PH-ASIGNADA", "(Medicina interna)", "text-bg-success")]
    [InlineData("PH-RECHAZADA", "Aún sin asignar", "text-bg-danger")]
    [InlineData("PH-PENDIENTE", "H3-B", "text-bg-secondary")]
    [InlineData("PH-NO-EXISTE", "No existe la solicitud.", "alert-danger")]
    public async Task EstadoPiso_PintaCadaCaso(string folio, string texto, string clase)
    {
        var html = await Html(await ClienteConSesion(RolesUrgencias.Medico), $"/Piso/Estado?folio={folio}");

        Assert.Contains(texto, html);
        Assert.Contains(clase, html);
    }

    // ------------------------------------------------------------------
    // Recepción y Triage (resultado en pantalla)
    // ------------------------------------------------------------------

    [Fact]
    public async Task Registrar_Permitido_MuestraFolioEdadYAvisoSinResponsable()
    {
        var client = await ClienteConSesion(RolesUrgencias.Recepcionista);

        var html = await Enviar(client, "/Recepcion/Registrar", "/Recepcion/Registrar?handler=Ingreso",
            new Dictionary<string, string>
            {
                ["Ingreso.PacienteUuid"] = PacientePermitido.ToString(),
                ["Ingreso.MotivoConsulta"] = "Fiebre"
            });

        Assert.Contains("URG-REG-00000001", html);
        Assert.Contains("(52 años)", html);
        Assert.Contains("TS-SIN-RESP-1", html);
    }

    [Fact]
    public async Task Registrar_Vencido_MuestraRechazoYAvisoATrabajoSocial()
    {
        var client = await ClienteConSesion(RolesUrgencias.Recepcionista);

        var html = await Enviar(client, "/Recepcion/Registrar", "/Recepcion/Registrar?handler=Ingreso",
            new Dictionary<string, string>
            {
                ["Ingreso.PacienteUuid"] = PacienteVencido.ToString(),
                ["Ingreso.MotivoConsulta"] = "Fiebre"
            });

        Assert.Contains("Derechohabiencia: <strong>Vencido</strong>", html);
        Assert.Contains("TS-AVISO-9", html);
        Assert.DoesNotContain("URG-REG-00000001", html);
    }

    [Fact]
    public async Task Registrar_NoIdentificado_MuestraFolioProvisionalYAviso()
    {
        var client = await ClienteConSesion(RolesUrgencias.Recepcionista);

        var html = await Enviar(client, "/Recepcion/Registrar", "/Recepcion/Registrar?handler=NoIdentificado",
            new Dictionary<string, string>
            {
                ["NoIdentificado.MotivoConsulta"] = "Inconsciente",
                ["NoIdentificado.DescripcionFisica"] = "Hombre adulto"
            });

        Assert.Contains("URG-PROV-00000001", html);
        Assert.Contains("TS-NI-1", html);
    }

    [Theory]
    [InlineData("URG-TRI-RECLASIF", "Sala de reanimación · Dra. Reanimación")]
    [InlineData("URG-TRI-NUEVO", "Consultorio Tres (Adultos)")]
    public async Task Triage_MuestraClasificacionYConsultorio(string folio, string consultorio)
    {
        var client = await ClienteConSesion(RolesUrgencias.Enfermeria);

        var html = await Enviar(client, $"/Triage/Clasificar?folio={folio}", "/Triage/Clasificar",
            new Dictionary<string, string> { ["Folio"] = folio, ["Datos.Justificacion"] = "Revisión" });

        Assert.Contains(consultorio, html);
        Assert.Equal(folio.EndsWith("RECLASIF", StringComparison.Ordinal), html.Contains("Alerta roja activa", StringComparison.Ordinal));
    }
}
