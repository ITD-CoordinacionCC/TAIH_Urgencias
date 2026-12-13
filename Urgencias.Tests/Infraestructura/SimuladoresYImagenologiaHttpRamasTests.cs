using System.Net;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Application.Repositorios;
using Urgencias.Domain.Comun;
using Urgencias.Domain.Entidades;
using Urgencias.Domain.Enums;
using Urgencias.Infrastructure.ModulosExternos.Http;
using Urgencias.Infrastructure.ModulosExternos.Simulados;
using Xunit;

namespace Urgencias.Tests.Infraestructura;

/// <summary>
/// Ramas que faltaban en los simuladores de Farmacia e Imagenología y en el cliente HTTP de Imagenología
/// (respuestas sin datos, sin estado o vacías).
/// </summary>
public sealed class SimuladoresYImagenologiaHttpRamasTests
{
    // ---------- Farmacia simulada ----------

    private readonly FarmaciaClienteSimulado _farmacia = new();

    [Fact]
    public async Task Farmacia_ClaveEnBlanco_NoEstaEnElCuadroBasico()
    {
        Assert.Null(await _farmacia.BuscarEnCuadroBasicoAsync("   "));
    }

    [Fact]
    public async Task Farmacia_ConsultarReceta_FolioVacioONoSimulado_DevuelveNull()
    {
        Assert.Null(await _farmacia.ConsultarRecetaAsync(""));
        Assert.Null(await _farmacia.ConsultarRecetaAsync("FAR-REAL-0001"));
    }

    [Fact]
    public async Task Farmacia_ConsultarReceta_SufijoR_EsRechazada()
    {
        var acuse = await _farmacia.ConsultarRecetaAsync(" FAR-SIM-ABC123-R ");

        Assert.NotNull(acuse);
        Assert.Equal(CodigosFarmacia.EstadoRechazada, acuse.Estado);
        Assert.Empty(acuse.Partidas);
    }

    [Fact]
    public async Task Farmacia_ConsultarEstado_FolioSimuladoDaElEstadoGenericoYElAjenoNull()
    {
        var estado = await _farmacia.ConsultarEstadoAsync("FAR-SIM-ABC123-P");

        Assert.NotNull(estado);
        Assert.Equal(CodigosFarmacia.AEstadoGenerico(CodigosFarmacia.EstadoParcialConVale), estado.Estado);
        Assert.Null(await _farmacia.ConsultarEstadoAsync("FAR-REAL-0001"));
    }

    // ---------- Imagenología simulada ----------

    private readonly ImagenologiaClienteSimulado _imagenologiaSimulada = new();

    [Fact]
    public async Task ImagenologiaSimulada_ConsultarEstado_FolioSimuladoInformadoYAjenoNull()
    {
        var estado = await _imagenologiaSimulada.ConsultarEstadoAsync("IMG-SIM-ABC123");

        Assert.NotNull(estado);
        Assert.Equal(EstadoSolicitud.Atendida, estado.Estado);
        Assert.False(string.IsNullOrWhiteSpace(estado.Resultado));
        Assert.Null(await _imagenologiaSimulada.ConsultarEstadoAsync("IMG-REAL-0001"));
        Assert.Null(await _imagenologiaSimulada.ConsultarSolicitudAsync("   "));
    }

    // ---------- Cliente HTTP de Imagenología ----------

    private sealed class RespuestaFija : HttpMessageHandler
    {
        private readonly HttpStatusCode _status;
        private readonly string _json;

        public RespuestaFija(HttpStatusCode status, string json)
        {
            _status = status;
            _json = json;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(_status)
            {
                Content = new StringContent(_json, Encoding.UTF8, "application/json")
            });
    }

    private static ImagenologiaClienteHttp ClienteQueResponde(HttpStatusCode status, string json)
    {
        var handler = new RespuestaFija(status, json);
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(ClienteModuloExternoHttpBase.NombreHttpClientSalida)
            .Returns(_ => new HttpClient(handler, disposeHandler: false));

        var repositorio = Substitute.For<ISolicitudExternaRepositorio>();
        repositorio.ObtenerOCrearAntesDeEnviarAsync(Arg.Any<SolicitudExternaRegistro>(), Arg.Any<CancellationToken>())
            .Returns(call => call.Arg<SolicitudExternaRegistro>());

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

        return new ImagenologiaClienteHttp(factory, gestorToken, repositorio, monitor, NullLogger<ImagenologiaClienteHttp>.Instance);
    }

    private static SolicitudEstudioImagen Solicitud() => new(
        Guid.NewGuid(), "URG-20261213-00001001", Guid.NewGuid(), TipoEstudioImagen.Ultrasonido,
        PrioridadEstudioImagen.Normal, Guid.NewGuid(), null);

    [Fact]
    public async Task ImagenologiaHttp_Crear_DatosSinAtributos_Lanza()
    {
        var cliente = ClienteQueResponde(HttpStatusCode.Created, """{"data":{}}""");

        await Assert.ThrowsAsync<HttpRequestException>(() => cliente.CrearSolicitudAsync(Solicitud()));
    }

    [Fact]
    public async Task ImagenologiaHttp_Crear_SinEstado_LoTomaComoSolicitada()
    {
        var cliente = ClienteQueResponde(HttpStatusCode.Created, """{"data":{"attributes":{"folioSolicitud":"IMG-2026-000099"}}}""");

        var acuse = await cliente.CrearSolicitudAsync(Solicitud());

        Assert.Equal("IMG-2026-000099", acuse.FolioSolicitud);
        Assert.Equal(CodigosImagenologia.EstadoSolicitada, acuse.Estado);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("""{"data":{}}""")]
    public async Task ImagenologiaHttp_Consultar_SinAtributos_DevuelveNull(string json)
    {
        Assert.Null(await ClienteQueResponde(HttpStatusCode.OK, json).ConsultarSolicitudAsync("IMG-2026-000099"));
    }

    [Theory]
    [InlineData("null")]
    [InlineData("{}")]
    public async Task ImagenologiaHttp_Catalogo_SinDatos_DevuelveListaVacia(string json)
    {
        Assert.Empty(await ClienteQueResponde(HttpStatusCode.OK, json).ObtenerCatalogoAsync());
    }
}
