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

/// <summary>CU24 (Persona C): el cliente HTTP de Quirófano lee y escribe el contrato acordado, incluidos los casos raros.</summary>
public sealed class QuirofanoClienteHttpTests
{
    private sealed class CapturaHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        public List<(HttpMethod Metodo, string Ruta, string? Cuerpo)> Recibidas { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var cuerpo = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            Recibidas.Add((request.Method, request.RequestUri!.PathAndQuery, cuerpo));
            return responder(request);
        }
    }

    private static HttpResponseMessage Json(HttpStatusCode status, string json) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private readonly ISolicitudExternaRepositorio _repositorio = Substitute.For<ISolicitudExternaRepositorio>();

    private QuirofanoClienteHttp CrearCliente(HttpMessageHandler handler)
    {
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(ClienteModuloExternoHttpBase.NombreHttpClientSalida)
            .Returns(_ => new HttpClient(handler, disposeHandler: false));

        _repositorio.ObtenerOCrearAntesDeEnviarAsync(Arg.Any<SolicitudExternaRegistro>(), Arg.Any<CancellationToken>())
            .Returns(call => call.Arg<SolicitudExternaRegistro>());

        var gestor = Substitute.For<IGestorTokenModuloExterno>();
        gestor.ObtenerTokenAsync(Arg.Any<DepartamentoExterno>(), Arg.Any<CancellationToken>()).Returns("jwt-servicio-prueba");

        var opciones = new OpcionesModulosExternos
        {
            Modulos =
            {
                [nameof(DepartamentoExterno.Quirofano)] = new OpcionesModuloExterno
                {
                    BaseUrl = "http://quirofano:5107",
                    TimeoutSegundos = 5,
                    MaxReintentos = 0
                }
            }
        };
        var monitor = Substitute.For<IOptionsMonitor<OpcionesModulosExternos>>();
        monitor.CurrentValue.Returns(opciones);

        return new QuirofanoClienteHttp(factory, gestor, _repositorio, monitor, NullLogger<QuirofanoClienteHttp>.Instance);
    }

    private static SolicitudCirugia Solicitud(bool requiereSangre) => new(
        Guid.Parse("11111111-1111-4111-8111-111111111111"),
        "URG-2026-0001",
        Guid.Parse("22222222-2222-4222-8222-222222222222"),
        Guid.Parse("33333333-3333-4333-8333-333333333333"),
        "APEND-01",
        "Apendicitis aguda",
        "K35.8",
        TipoCirugia.Urgente,
        null,
        null,
        requiereSangre,
        "ERITROCITOS",
        2,
        []);

    // ---- Catálogo ----

    [Fact]
    public async Task Procedimientos_LeeElCatalogoDelSobre()
    {
        var handler = new CapturaHandler(_ => Json(HttpStatusCode.OK,
            """{"data":{"type":"procedimientos","attributes":[{"claveProcedimiento":"APEND-01","nombre":"Apendicectomía","especialidad":"Cirugía general","duracionMinutos":60}]}}"""));

        var catalogo = await CrearCliente(handler).ObtenerProcedimientosAsync();

        var p = Assert.Single(catalogo);
        Assert.Equal("APEND-01", p.ClaveProcedimiento);
        Assert.Equal("/api/externa/v1/procedimientos", Assert.Single(handler.Recibidas).Ruta);
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound, "")]
    [InlineData(HttpStatusCode.OK, """{"data":null}""")]
    [InlineData(HttpStatusCode.OK, """{"data":{"type":"procedimientos"}}""")]
    public async Task Procedimientos_SinDatos_DevuelveListaVacia(HttpStatusCode status, string cuerpo)
    {
        var handler = new CapturaHandler(_ => Json(status, cuerpo));

        Assert.Empty(await CrearCliente(handler).ObtenerProcedimientosAsync());
    }

    // ---- Enviar solicitud ----

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Enviar_MandaSangreSoloSiSeRequiere_YTipoUrgente(bool requiereSangre)
    {
        var handler = new CapturaHandler(_ => Json(HttpStatusCode.Created,
            """{"data":{"type":"solicitudCirugia","attributes":{"folioSolicitud":"QX-SOL-1","estado":"SOLICITADA"}}}"""));

        await CrearCliente(handler).EnviarSolicitudCirugiaAsync(Solicitud(requiereSangre));

        var (metodo, ruta, cuerpo) = Assert.Single(handler.Recibidas);
        Assert.Equal(HttpMethod.Post, metodo);
        Assert.Equal("/api/externa/v1/solicitudes-cirugia", ruta);
        var a = JsonDocument.Parse(cuerpo!).RootElement.GetProperty("data").GetProperty("attributes");
        Assert.Equal("URGENTE", a.GetProperty("tipoCirugia").GetString());
        Assert.Equal(requiereSangre ? JsonValueKind.String : JsonValueKind.Null, a.GetProperty("componenteSangre").ValueKind);
        Assert.Equal(requiereSangre ? JsonValueKind.Number : JsonValueKind.Null, a.GetProperty("unidadesSangre").ValueKind);
    }

    [Fact]
    public async Task Enviar_SinFolioNiEstado_UsaValoresPorDefectoYAvisosNoArreglo()
    {
        var handler = new CapturaHandler(_ => Json(HttpStatusCode.Created,
            """{"data":{"type":"solicitudCirugia","attributes":{"avisos":{"detalle":"no es lista"}}}}"""));

        var acuse = await CrearCliente(handler).EnviarSolicitudCirugiaAsync(Solicitud(false));

        Assert.Equal(string.Empty, acuse.FolioSolicitud);
        Assert.Equal("SOLICITADA", acuse.Estado);
        Assert.Null(acuse.FechaSolicitud);
        Assert.Empty(acuse.Avisos);
    }

    [Fact]
    public async Task Enviar_FormateaCadaTipoDeAviso()
    {
        var handler = new CapturaHandler(_ => Json(HttpStatusCode.Created, """
            {"data":{"type":"solicitudCirugia","attributes":{"folioSolicitud":"QX-SOL-2","estado":"SOLICITADA","avisos":[
              "Texto simple",
              "   ",
              {"mensaje":"Solo mensaje"},
              {"FOLIOSOLICITUD":"QX-SOL-0","estado":"PROGRAMADA"},
              {"folioSolicitud":"QX-SOL-9"},
              {"otro":1},
              42
            ]}}}
            """));

        var acuse = await CrearCliente(handler).EnviarSolicitudCirugiaAsync(Solicitud(false));

        Assert.Equal(
            ["Texto simple", "Solo mensaje", "QX-SOL-0 (PROGRAMADA)", "QX-SOL-9", """{"otro":1}""", "42"],
            acuse.Avisos);
    }

    [Theory]
    [InlineData("RECHAZADA", EstadoSolicitudExternaRegistro.Rechazada)]
    [InlineData("cancelada", EstadoSolicitudExternaRegistro.Cancelada)]
    [InlineData("PROGRAMADA", EstadoSolicitudExternaRegistro.Enviada)]
    public async Task Enviar_GuardaElEstadoQueRespondioQuirofano(string estado, EstadoSolicitudExternaRegistro esperado)
    {
        var handler = new CapturaHandler(_ => Json(HttpStatusCode.Created,
            """{"data":{"type":"solicitudCirugia","attributes":{"folioSolicitud":"QX-SOL-3","estado":"ESTADO"}}}""".Replace("ESTADO", estado, StringComparison.Ordinal)));

        var acuse = await CrearCliente(handler).EnviarSolicitudCirugiaAsync(Solicitud(false));

        Assert.Equal(estado, acuse.Estado);
        await _repositorio.Received(1).RegistrarResultadoEnvioAsync(
            Arg.Any<Guid>(), Arg.Is<string?>("QX-SOL-3"), Arg.Is(esperado), Arg.Is<string?>(estado),
            Arg.Is<string?>(e => e == null), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Enviar_RespuestaSinAtributos_EsUnError()
    {
        var handler = new CapturaHandler(_ => Json(HttpStatusCode.Created, """{"data":null}"""));

        await Assert.ThrowsAsync<HttpRequestException>(() => CrearCliente(handler).EnviarSolicitudCirugiaAsync(Solicitud(false)));
    }

    [Fact]
    public async Task Enviar_SolicitudNula_Falla()
    {
        var handler = new CapturaHandler(_ => Json(HttpStatusCode.OK, "{}"));

        await Assert.ThrowsAsync<ArgumentNullException>(() => CrearCliente(handler).EnviarSolicitudCirugiaAsync(null!));
    }

    [Fact]
    public async Task Enviar_QuirofanoRechaza422_QuedaRechazadaYPropagaElError()
    {
        var handler = new CapturaHandler(_ => Json(HttpStatusCode.UnprocessableEntity,
            """{"errors":[{"code":"PROCEDIMIENTO_INVALIDO","detail":"No existe el procedimiento"}]}"""));

        await Assert.ThrowsAnyAsync<HttpRequestException>(() => CrearCliente(handler).EnviarSolicitudCirugiaAsync(Solicitud(false)));

        await _repositorio.Received(1).RegistrarResultadoEnvioAsync(
            Arg.Any<Guid>(), Arg.Is<string?>(f => f == null), Arg.Is(EstadoSolicitudExternaRegistro.Rechazada), Arg.Is<string?>(e => e == null),
            Arg.Any<string?>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>());
    }

    // ---- Consultar solicitud ----

    [Fact]
    public async Task Consultar_ConCirugiaProgramada_MapeaTodo()
    {
        var handler = new CapturaHandler(_ => Json(HttpStatusCode.OK, """
            {"data":{"type":"solicitudCirugia","attributes":{"folioSolicitud":"QX-SOL-4","folioReferencia":"URG-1","estado":"PROGRAMADA",
              "cirugia":{"folioCirugia":"QX-CIR-1","estado":"PROGRAMADA","claveSala":"SALA-2","inicioProgramado":"2026-12-13T08:00:00","finProgramado":"2026-12-13T09:30:00"}}}}
            """));

        var estado = await CrearCliente(handler).ConsultarSolicitudAsync("QX SOL-4");

        Assert.NotNull(estado);
        Assert.Equal("QX-SOL-4", estado.FolioSolicitud);
        Assert.Equal("SALA-2", estado.Cirugia!.ClaveSala);
        Assert.Equal("/api/externa/v1/solicitudes-cirugia/QX%20SOL-4", Assert.Single(handler.Recibidas).Ruta);
    }

    [Fact]
    public async Task Consultar_SinCamposNiCirugia_UsaElFolioPedido()
    {
        var handler = new CapturaHandler(_ => Json(HttpStatusCode.OK,
            """{"data":{"type":"solicitudCirugia","attributes":{"cirugia":{}}}}"""));

        var estado = await CrearCliente(handler).ConsultarSolicitudAsync("QX-SOL-5");

        Assert.NotNull(estado);
        Assert.Equal("QX-SOL-5", estado.FolioSolicitud);
        Assert.Equal(string.Empty, estado.Estado);
        Assert.Equal(string.Empty, estado.Cirugia!.FolioCirugia);
        Assert.Equal(string.Empty, estado.Cirugia.Estado);
    }

    [Fact]
    public async Task Consultar_SinCirugia_DejaCirugiaNula()
    {
        var handler = new CapturaHandler(_ => Json(HttpStatusCode.OK,
            """{"data":{"type":"solicitudCirugia","attributes":{"folioSolicitud":"QX-SOL-6","estado":"RECHAZADA","motivoRechazo":"Sin sala"}}}"""));

        var estado = await CrearCliente(handler).ConsultarSolicitudAsync("QX-SOL-6");

        Assert.Equal("Sin sala", estado!.MotivoRechazo);
        Assert.Null(estado.Cirugia);
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound, "")]
    [InlineData(HttpStatusCode.OK, """{"data":null}""")]
    public async Task Consultar_NoExiste_DevuelveNulo(HttpStatusCode status, string cuerpo)
    {
        var handler = new CapturaHandler(_ => Json(status, cuerpo));

        Assert.Null(await CrearCliente(handler).ConsultarSolicitudAsync("QX-NO"));
    }
}
