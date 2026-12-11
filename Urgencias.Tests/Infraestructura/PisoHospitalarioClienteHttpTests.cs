using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Application.Repositorios;
using Urgencias.Domain.Entidades;
using Urgencias.Domain.Enums;
using Urgencias.Infrastructure.ModulosExternos.Http;
using Xunit;

namespace Urgencias.Tests.Infraestructura;

/// <summary>CU25: el cliente HTTP habla el contrato que confirmó Piso (reservas-cama).</summary>
public sealed class PisoHospitalarioClienteHttpTests
{
    private sealed class CapturaHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _responder;
        public List<(HttpMethod Metodo, string Ruta, string? Cuerpo, string? Authorization)> Recibidas { get; } = [];

        public CapturaHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) => _responder = responder;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var cuerpo = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            Recibidas.Add((request.Method, request.RequestUri!.PathAndQuery, cuerpo, request.Headers.Authorization?.ToString()));
            return _responder(request);
        }
    }

    /// <summary>Reloj fijo con zona de México (UTC-6) para probar la fecha local sin zona.</summary>
    private sealed class RelojMexico(DateTimeOffset utc) : TimeProvider
    {
        private static readonly TimeZoneInfo Mexico =
            TimeZoneInfo.CreateCustomTimeZone("MX-prueba", TimeSpan.FromHours(-6), "México", "México");

        public override DateTimeOffset GetUtcNow() => utc;

        public override TimeZoneInfo LocalTimeZone => Mexico;
    }

    private static HttpResponseMessage Json(HttpStatusCode status, string json) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private static PisoHospitalarioClienteHttp CrearCliente(HttpMessageHandler handler, TimeProvider? reloj = null)
    {
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(ClienteModuloExternoHttpBase.NombreHttpClientSalida)
            .Returns(_ => new HttpClient(handler, disposeHandler: false));

        var repositorio = Substitute.For<ISolicitudExternaRepositorio>();
        repositorio.ObtenerOCrearAntesDeEnviarAsync(Arg.Any<SolicitudExternaRegistro>(), Arg.Any<CancellationToken>())
            .Returns(call => call.Arg<SolicitudExternaRegistro>());

        // Hoy Piso entra sin token: el gestor devuelve null y no se manda Authorization.
        var gestorToken = Substitute.For<IGestorTokenModuloExterno>();
        gestorToken.ObtenerTokenAsync(Arg.Any<DepartamentoExterno>(), Arg.Any<CancellationToken>()).Returns((string?)null);

        var opciones = new OpcionesModulosExternos
        {
            Modulos =
            {
                [nameof(DepartamentoExterno.PisoHospitalario)] = new OpcionesModuloExterno
                {
                    BaseUrl = "http://piso-api:5103",
                    TimeoutSegundos = 5,
                    MaxReintentos = 0
                }
            }
        };
        var monitor = Substitute.For<IOptionsMonitor<OpcionesModulosExternos>>();
        monitor.CurrentValue.Returns(opciones);

        return new PisoHospitalarioClienteHttp(
            factory, gestorToken, repositorio, monitor, NullLogger<PisoHospitalarioClienteHttp>.Instance, reloj);
    }

    private static SolicitudIngresoPiso CrearSolicitud(ServicioDestinoPiso servicio = ServicioDestinoPiso.TerapiaIntensiva) => new(
        Guid.Parse("019b0a6e-5c21-7d3a-9f4e-2b8c1d0e3f46"),
        "URG-20261210-50000001",
        Guid.Parse("3f6c1a52-8d0e-4b7a-9c1d-2e5f7a8b9c01"),
        Guid.Parse("a1b2c3d4-e5f6-4a7b-8c9d-0e1f2a3b4c5d"),
        servicio,
        [
            new DiagnosticoContrato("E11.9", "Diabetes mellitus tipo 2", "SECUNDARIO", "DEFINITIVO"),
            new DiagnosticoContrato("J18.9", "Neumonía, no especificada", "PRINCIPAL", "PRESUNTIVO")
        ],
        true,
        "Neumonía con hipoxemia",
        60,
        false,
        []);

    [Fact]
    public async Task Enviar_MandaReservaCamaConLosCamposDePisoYLeeElFolioReserva()
    {
        var handler = new CapturaHandler(_ => Json(HttpStatusCode.Created,
            """{"data":{"type":"reservaCama","attributes":{"folioReserva":"PH-RC-2026-000001","servicio":"TERAPIA_INTENSIVA","estado":"SOLICITADA"}}}"""));
        // 10 dic 2026 20:30 en México (UTC-6) = 11 dic 02:30 UTC.
        var reloj = new RelojMexico(new DateTimeOffset(2026, 12, 11, 2, 30, 0, TimeSpan.Zero));

        var acuse = await CrearCliente(handler, reloj).EnviarSolicitudIngresoAsync(CrearSolicitud());

        Assert.Equal("PH-RC-2026-000001", acuse.FolioSolicitud);
        Assert.Equal("SOLICITADA", acuse.Estado);

        var (metodo, ruta, cuerpo, authorization) = Assert.Single(handler.Recibidas);
        Assert.Equal(HttpMethod.Post, metodo);
        Assert.Equal("/api/reservas-cama", ruta);
        Assert.Null(authorization);

        using var doc = JsonDocument.Parse(cuerpo!);
        var data = doc.RootElement.GetProperty("data");
        Assert.Equal("reservaCama", data.GetProperty("type").GetString());
        var a = data.GetProperty("attributes");
        Assert.Equal("URG", a.GetProperty("moduloOrigen").GetString());
        Assert.Equal("019b0a6e-5c21-7d3a-9f4e-2b8c1d0e3f46", a.GetProperty("claveOrigen").GetString());
        Assert.Equal("URG-20261210-50000001", a.GetProperty("folioReferencia").GetString());
        Assert.Equal("TERAPIA_INTENSIVA", a.GetProperty("servicio").GetString());
        Assert.Equal("2026-12-10T20:30:00", a.GetProperty("fechaIngresoEstimada").GetString());
        Assert.Equal("J18.9 Neumonía, no especificada", a.GetProperty("diagnosticoIngreso").GetString());
        Assert.Equal("URGENTE", a.GetProperty("prioridad").GetString());
        Assert.Equal("a1b2c3d4-e5f6-4a7b-8c9d-0e1f2a3b4c5d", a.GetProperty("medicoSolicitanteUuid").GetString());
    }

    [Fact]
    public async Task Consultar_Asignada_DevuelveHabitacionYCama()
    {
        var handler = new CapturaHandler(_ => Json(HttpStatusCode.OK,
            """{"data":{"type":"reservaCama","attributes":{"folioReserva":"PH-RC-2026-000001","folioReferencia":"URG-20261210-50000001","servicio":"HOSPITALIZACION","estado":"ASIGNADA","habitacion":"204","cama":2}}}"""));

        var estado = await CrearCliente(handler).ConsultarSolicitudAsync("PH-RC-2026-000001");

        Assert.NotNull(estado);
        Assert.Equal("ASIGNADA", estado!.Estado);
        Assert.Equal("Habitación 204 · Cama 2", estado.Cama!.ClaveCama);
        Assert.Equal("/api/reservas-cama/PH-RC-2026-000001", Assert.Single(handler.Recibidas).Ruta);
    }

    [Fact]
    public async Task Consultar_Rechazada_DevuelveMotivoYSinCama()
    {
        var handler = new CapturaHandler(_ => Json(HttpStatusCode.OK,
            """{"data":{"attributes":{"folioReserva":"PH-RC-2026-000002","estado":"RECHAZADA","motivoRechazo":"Sin camas en terapia intensiva"}}}"""));

        var estado = await CrearCliente(handler).ConsultarSolicitudAsync("PH-RC-2026-000002");

        Assert.Equal("RECHAZADA", estado!.Estado);
        Assert.Equal("Sin camas en terapia intensiva", estado.MotivoRechazo);
        Assert.Null(estado.Cama);
    }

    [Fact]
    public async Task Consultar_404_DevuelveNull()
    {
        var handler = new CapturaHandler(_ => new HttpResponseMessage(HttpStatusCode.NotFound));

        Assert.Null(await CrearCliente(handler).ConsultarSolicitudAsync("PH-RC-NO-EXISTE"));
    }

    [Fact]
    public async Task Disponibilidad_CuentaElTotalDeCamasLibres()
    {
        var handler = new CapturaHandler(_ => Json(HttpStatusCode.OK, """
            {"data":[
              {"type":"cama","id":"1","attributes":{"habitacion":"201","cama":"A","estado":"LIBRE","servicio":"HOSPITALIZACION"}},
              {"type":"cama","id":"2","attributes":{"habitacion":"201","cama":"B","estado":"LIBRE"}},
              {"type":"cama","id":"3","attributes":{"habitacion":"UTI-1","cama":"1","estado":"LIBRE","servicio":"TERAPIA_INTENSIVA"}},
              {"type":"cama","id":"4","attributes":{"habitacion":"202","cama":"A","estado":"OCUPADA"}}
            ]}
            """));

        var lista = await CrearCliente(handler).ObtenerDisponibilidadAsync();

        Assert.Equal("/api/camas?estado=LIBRE", Assert.Single(handler.Recibidas).Ruta);
        Assert.Equal(3, lista.CamasLibres);
        Assert.Contains(lista.Camas, c => c.Habitacion == "UTI-1" && c.Cama == "1");
    }

    [Fact]
    public async Task Disponibilidad_ConSobreDataAttributesDePisoReal_CuentaCamasLibres()
    {
        var handler = new CapturaHandler(_ => Json(HttpStatusCode.OK, """
            {
              "data": {
                "type": "camas",
                "attributes": [
                  { "habitacion": "201", "cama": "201-A", "estado": "LIBRE" },
                  { "habitacion": "201", "cama": "201-B", "estado": "LIBRE" },
                  { "habitacion": "202", "cama": "202-A", "estado": "OCUPADA" }
                ]
              }
            }
            """));

        var lista = await CrearCliente(handler).ObtenerDisponibilidadAsync();

        Assert.Equal(2, lista.CamasLibres);
        Assert.Contains(lista.Camas, c => c.Habitacion == "201" && c.Cama == "201-A");
        Assert.Contains(lista.Camas, c => c.Habitacion == "201" && c.Cama == "201-B");
    }

    [Fact]
    public async Task Consultar_AsignadaConFechaAsignacion_LaDevuelveEnCama()
    {
        var handler = new CapturaHandler(_ => Json(HttpStatusCode.OK,
            """{"data":{"type":"reservaCama","attributes":{"folioReserva":"PH-RC-2026-000010","servicio":"HOSPITALIZACION","estado":"ASIGNADA","habitacion":"305","cama":"305-B","fechaAsignacion":"2026-12-10T21:15:00"}}}"""));

        var estado = await CrearCliente(handler).ConsultarSolicitudAsync("PH-RC-2026-000010");

        Assert.NotNull(estado?.Cama);
        Assert.Equal(new DateTime(2026, 12, 10, 21, 15, 0, DateTimeKind.Unspecified), estado!.Cama!.FechaAsignacion);
    }

    [Fact]
    public void DiagnosticoIngreso_SinDiagnosticos_EsNull()
    {
        Assert.Null(PisoHospitalarioClienteHttp.DiagnosticoIngreso([]));
    }
}
