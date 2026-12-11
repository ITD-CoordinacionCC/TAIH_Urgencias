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

/// <summary>CU22: el cliente HTTP habla el contrato que confirmó Imagenología (solicitudes y catálogo).</summary>
public sealed class ImagenologiaClienteHttpTests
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

    /// <summary>Reloj fijo con zona de México (UTC-6) para probar el paso de UTC a hora local sin zona.</summary>
    private sealed class RelojMexico : TimeProvider
    {
        private static readonly TimeZoneInfo Mexico =
            TimeZoneInfo.CreateCustomTimeZone("MX-prueba", TimeSpan.FromHours(-6), "México", "México");

        public override TimeZoneInfo LocalTimeZone => Mexico;
    }

    private static HttpResponseMessage Json(HttpStatusCode status, string json) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private static ImagenologiaClienteHttp CrearCliente(HttpMessageHandler handler)
    {
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(ClienteModuloExternoHttpBase.NombreHttpClientSalida)
            .Returns(_ => new HttpClient(handler, disposeHandler: false));

        var repositorio = Substitute.For<ISolicitudExternaRepositorio>();
        repositorio.ObtenerOCrearAntesDeEnviarAsync(Arg.Any<SolicitudExternaRegistro>(), Arg.Any<CancellationToken>())
            .Returns(call => call.Arg<SolicitudExternaRegistro>());

        // Hoy Imagenología entra sin token: el gestor devuelve null y no se manda Authorization.
        var gestorToken = Substitute.For<IGestorTokenModuloExterno>();
        gestorToken.ObtenerTokenAsync(Arg.Any<DepartamentoExterno>(), Arg.Any<CancellationToken>()).Returns((string?)null);

        var opciones = new OpcionesModulosExternos
        {
            Modulos =
            {
                [nameof(DepartamentoExterno.Imagenologia)] = new OpcionesModuloExterno
                {
                    BaseUrl = "http://imagenologia-api:5027",
                    TimeoutSegundos = 5,
                    MaxReintentos = 0
                }
            }
        };
        var monitor = Substitute.For<IOptionsMonitor<OpcionesModulosExternos>>();
        monitor.CurrentValue.Returns(opciones);

        return new ImagenologiaClienteHttp(
            factory, gestorToken, repositorio, monitor, NullLogger<ImagenologiaClienteHttp>.Instance, new RelojMexico());
    }

    private static SolicitudEstudioImagen CrearSolicitud() => new(
        Guid.Parse("019b0a6e-5c21-7d3a-9f4e-2b8c1d0e3f46"),
        "URG-20261210-60000001",
        Guid.Parse("3f6c1a52-8d0e-4b7a-9c1d-2e5f7a8b9c01"),
        TipoEstudioImagen.RadiografiaPortatil,
        PrioridadEstudioImagen.Urgente,
        Guid.Parse("a1b2c3d4-e5f6-4a7b-8c9d-0e1f2a3b4c5d"),
        "Paciente en sala de choque");

    [Fact]
    public async Task Crear_MandaLaSolicitudConLosCamposDeImagenologiaYLeeElFolio()
    {
        var handler = new CapturaHandler(_ => Json(HttpStatusCode.Created,
            """{"data":{"type":"solicitudEstudio","attributes":{"solicitudId":"36d1d152-635f-4f70-952c-9a1f1bc06f77","folioSolicitud":"IMG-2026-000001","estado":"SOLICITADA"}}}"""));

        var acuse = await CrearCliente(handler).CrearSolicitudAsync(CrearSolicitud());

        Assert.Equal("IMG-2026-000001", acuse.FolioSolicitud);
        Assert.Equal("SOLICITADA", acuse.Estado);

        var (metodo, ruta, cuerpo, authorization) = Assert.Single(handler.Recibidas);
        Assert.Equal(HttpMethod.Post, metodo);
        Assert.Equal("/api/solicitudes", ruta);
        Assert.Null(authorization);

        using var doc = JsonDocument.Parse(cuerpo!);
        var data = doc.RootElement.GetProperty("data");
        Assert.Equal("solicitudEstudio", data.GetProperty("type").GetString());
        var a = data.GetProperty("attributes");
        Assert.Equal("URG", a.GetProperty("moduloOrigen").GetString());
        Assert.Equal("019b0a6e-5c21-7d3a-9f4e-2b8c1d0e3f46", a.GetProperty("claveOrigen").GetString());
        Assert.Equal("URG-20261210-60000001", a.GetProperty("folioReferencia").GetString());
        Assert.Equal("3f6c1a52-8d0e-4b7a-9c1d-2e5f7a8b9c01", a.GetProperty("pacienteUuid").GetString());
        Assert.Equal("RADIOGRAFIA_PORTATIL", a.GetProperty("estudio").GetString());
        Assert.Equal("URGENTE", a.GetProperty("prioridad").GetString());
        Assert.Equal("a1b2c3d4-e5f6-4a7b-8c9d-0e1f2a3b4c5d", a.GetProperty("medicoSolicitanteUuid").GetString());
        Assert.Equal("Paciente en sala de choque", a.GetProperty("indicaciones").GetString());
    }

    [Fact]
    public async Task Crear_DatosInvalidos_LanzaErrorConElCodigo400()
    {
        var handler = new CapturaHandler(_ => Json(HttpStatusCode.BadRequest,
            """{"errors":[{"code":"ESTUDIO_INVALIDO","title":"Estudio no válido","detail":"El estudio no existe en el catálogo","status":400}]}"""));

        var ex = await Assert.ThrowsAnyAsync<HttpRequestException>(() => CrearCliente(handler).CrearSolicitudAsync(CrearSolicitud()));

        Assert.Equal(HttpStatusCode.BadRequest, ex.StatusCode);
    }

    [Fact]
    public async Task Consultar_Informada_DevuelveRealizacionEInformeEnHoraLocal()
    {
        var handler = new CapturaHandler(_ => Json(HttpStatusCode.OK, """
            {"data":{"type":"solicitudEstudio","attributes":{
              "solicitudId":"36d1d152-635f-4f70-952c-9a1f1bc06f77",
              "folioSolicitud":"IMG-2026-000001",
              "estudio":"RADIOGRAFIA_PORTATIL",
              "estado":"INFORMADA",
              "fechaActualizacion":"2026-12-10T15:20:00",
              "motivoCancelacion":null,
              "realizacion":{"accessionNumber":"ACC-2026-000031","dicomStudyInstanceUid":"1.2.840.113619.2.55","pacsStudyId":"pacs-study-98765","realizadoEn":"2026-12-10T21:10:14+00:00"},
              "informe":{"informeId":1,"radiologoUuid":"b3f1a814-5d63-4ee1-8af2-6e19b6c2f809","hallazgos":"No se observan lesiones óseas agudas.","impresion":"Estudio sin alteraciones agudas.","fechaInterpretacion":"2026-12-10T21:20:00+00:00","firmado":true}
            }}}
            """));

        var estado = await CrearCliente(handler).ConsultarSolicitudAsync("IMG-2026-000001");

        Assert.NotNull(estado);
        Assert.Equal("/api/solicitudes/IMG-2026-000001", Assert.Single(handler.Recibidas).Ruta);
        Assert.Equal("INFORMADA", estado.Estado);
        Assert.Equal("RADIOGRAFIA_PORTATIL", estado.Estudio);
        Assert.Equal(new DateTime(2026, 12, 10, 15, 20, 0, DateTimeKind.Unspecified), estado.FechaActualizacion);

        var realizacion = estado.Realizacion;
        Assert.NotNull(realizacion);
        Assert.Equal("ACC-2026-000031", realizacion.AccessionNumber);
        Assert.Equal(new DateTime(2026, 12, 10, 15, 10, 14, DateTimeKind.Unspecified), realizacion.RealizadoEn);

        var informe = estado.Informe;
        Assert.NotNull(informe);
        Assert.Equal("No se observan lesiones óseas agudas.", informe.Hallazgos);
        Assert.Equal("Estudio sin alteraciones agudas.", informe.Impresion);
        Assert.Equal(new DateTime(2026, 12, 10, 15, 20, 0, DateTimeKind.Unspecified), informe.FechaInterpretacion);
        Assert.Equal(Guid.Parse("b3f1a814-5d63-4ee1-8af2-6e19b6c2f809"), informe.RadiologoUuid);
        Assert.True(informe.Firmado);
    }

    [Fact]
    public async Task Consultar_Solicitada_SinRealizacionNiInforme()
    {
        var handler = new CapturaHandler(_ => Json(HttpStatusCode.OK,
            """{"data":{"attributes":{"folioSolicitud":"IMG-2026-000002","estudio":"TOMOGRAFIA","estado":"SOLICITADA","realizacion":null,"informe":null}}}"""));

        var estado = await CrearCliente(handler).ConsultarSolicitudAsync("IMG-2026-000002");

        Assert.NotNull(estado);
        Assert.Equal("SOLICITADA", estado.Estado);
        Assert.Null(estado.Realizacion);
        Assert.Null(estado.Informe);
    }

    [Fact]
    public async Task Consultar_404_DevuelveNull()
    {
        var handler = new CapturaHandler(_ => new HttpResponseMessage(HttpStatusCode.NotFound));

        Assert.Null(await CrearCliente(handler).ConsultarSolicitudAsync("IMG-NO-EXISTE"));
    }

    [Fact]
    public async Task Catalogo_LeeCodigoNombreYModalidad()
    {
        var handler = new CapturaHandler(_ => Json(HttpStatusCode.OK, """
            {"data":[
              {"type":"estudioCatalogo","id":"3","attributes":{"codigo":"FLUOROSCOPIA","nombre":"Fluoroscopía","modalidad":"RX","nombreModalidad":"Radiografia","duracionMinutos":30,"requiereContraste":false,"indicaciones":null}},
              {"type":"estudioCatalogo","id":"5","attributes":{"codigo":"TOMOGRAFIA","nombre":"Tomografía","modalidad":"CT","requiereContraste":true}}
            ]}
            """));

        var catalogo = await CrearCliente(handler).ObtenerCatalogoAsync();

        Assert.Equal("/api/catalogo/estudios", Assert.Single(handler.Recibidas).Ruta);
        Assert.Equal(2, catalogo.Count);
        Assert.Equal("FLUOROSCOPIA", catalogo[0].Codigo);
        Assert.Equal("Fluoroscopía", catalogo[0].Nombre);
        Assert.Equal("RX", catalogo[0].Modalidad);
        Assert.True(catalogo[1].RequiereContraste);
    }
}
