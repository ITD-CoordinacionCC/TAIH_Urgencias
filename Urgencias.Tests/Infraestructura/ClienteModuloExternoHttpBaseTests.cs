using System.Net;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using Urgencias.Application.Repositorios;
using Urgencias.Domain.Entidades;
using Urgencias.Domain.Enums;
using Urgencias.Infrastructure.ModulosExternos.Http;
using Xunit;

namespace Urgencias.Tests.Infraestructura;

public sealed class ClienteModuloExternoHttpBaseTests
{
    private sealed record PayloadPrueba(Guid UidOrigen, Guid PacienteUuid);
    private sealed record RespuestaPrueba(string Folio, string Estado);

    private sealed class ClientePrueba : ClienteModuloExternoHttpBase
    {
        public ClientePrueba(
            IHttpClientFactory factory,
            IGestorTokenModuloExterno gestorToken,
            ISolicitudExternaRepositorio repositorio,
            IOptionsMonitor<OpcionesModulosExternos> opciones)
            : base(
                DepartamentoExterno.BancoDeSangre,
                factory,
                gestorToken,
                repositorio,
                opciones,
                NullLogger.Instance)
        {
        }

        public Task<(SolicitudExternaRegistro Registro, RespuestaPrueba? Respuesta)> EnviarAsync(
            SolicitudExternaRegistro registro,
            PayloadPrueba payload) =>
            EnviarConRegistroPrevioAsync<PayloadPrueba, RespuestaPrueba>(
                registro,
                "/api/solicitudes",
                payload,
                r => (r.Folio, EstadoSolicitudExternaRegistro.Enviada, r.Estado));

        public Task<RespuestaPrueba?> ConsultarAsync(string folio) =>
            ConsultarGetAsync<RespuestaPrueba>($"/api/solicitudes/{folio}");
    }

    private sealed class SecuenciaHandler : HttpMessageHandler
    {
        private readonly Queue<Func<HttpRequestMessage, HttpResponseMessage>> _respuestas;
        public List<string?> IdempotencyKeysRecibidas { get; } = [];
        public List<string?> AuthorizationRecibidos { get; } = [];

        public SecuenciaHandler(params Func<HttpRequestMessage, HttpResponseMessage>[] respuestas)
        {
            _respuestas = new Queue<Func<HttpRequestMessage, HttpResponseMessage>>(respuestas);
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var key = request.Headers.TryGetValues("Idempotency-Key", out var vals) ? vals.FirstOrDefault() : null;
            IdempotencyKeysRecibidas.Add(key);
            AuthorizationRecibidos.Add(request.Headers.Authorization?.ToString());

            return Task.FromResult(_respuestas.Dequeue()(request));
        }
    }

    [Fact]
    public async Task EnviarConRegistroPrevio_GuardaAntesDeEnviarYReintentaConMismoUidOrigenEn503()
    {
        var ordenEventos = new List<string>();
        var uidOrigen = Guid.NewGuid();

        var repositorio = Substitute.For<ISolicitudExternaRepositorio>();
        repositorio.ObtenerOCrearAntesDeEnviarAsync(Arg.Any<SolicitudExternaRegistro>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                ordenEventos.Add("guardar_antes");
                return call.Arg<SolicitudExternaRegistro>();
            });

        var handler = new SecuenciaHandler(
            _ =>
            {
                ordenEventos.Add("http_intento_1");
                return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
            },
            _ =>
            {
                ordenEventos.Add("http_intento_2");
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("{\"folio\":\"BS-001\",\"estado\":\"recibida\"}", Encoding.UTF8, "application/json")
                };
            });

        var gestorToken = Substitute.For<IGestorTokenModuloExterno>();
        gestorToken.ObtenerTokenAsync(DepartamentoExterno.BancoDeSangre, Arg.Any<CancellationToken>())
            .Returns("token-valido");

        var cliente = CrearCliente(handler, gestorToken, repositorio);

        var registro = new SolicitudExternaRegistro
        {
            Modulo = DepartamentoExterno.BancoDeSangre,
            UidOrigen = uidOrigen,
            PacienteUuid = Guid.NewGuid(),
            UidTriage = Guid.NewGuid()
        };

        var (actualizado, respuesta) = await cliente.EnviarAsync(registro, new PayloadPrueba(uidOrigen, registro.PacienteUuid!.Value));

        Assert.Equal(["guardar_antes", "http_intento_1", "http_intento_2"], ordenEventos);
        Assert.Equal(2, handler.IdempotencyKeysRecibidas.Count);
        Assert.All(handler.IdempotencyKeysRecibidas, k => Assert.Equal(uidOrigen.ToString("D"), k));
        Assert.Equal("BS-001", actualizado.FolioExterno);
        Assert.Equal(EstadoSolicitudExternaRegistro.Enviada, actualizado.Estado);
        Assert.Equal("recibida", respuesta?.Estado);

        await repositorio.Received(1).RegistrarResultadoEnvioAsync(
            registro.Id,
            "BS-001",
            EstadoSolicitudExternaRegistro.Enviada,
            "recibida",
            null,
            Arg.Any<DateTimeOffset>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task EnviarConRegistroPrevio_CuandoResponde401_InvalidaTokenYReintentaConTokenNuevo()
    {
        var repositorio = Substitute.For<ISolicitudExternaRepositorio>();
        repositorio.ObtenerOCrearAntesDeEnviarAsync(Arg.Any<SolicitudExternaRegistro>(), Arg.Any<CancellationToken>())
            .Returns(call => call.Arg<SolicitudExternaRegistro>());

        var handler = new SecuenciaHandler(
            _ => new HttpResponseMessage(HttpStatusCode.Unauthorized),
            _ => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{\"folio\":\"BS-002\",\"estado\":\"recibida\"}", Encoding.UTF8, "application/json")
            });

        var gestorToken = Substitute.For<IGestorTokenModuloExterno>();
        gestorToken.ObtenerTokenAsync(DepartamentoExterno.BancoDeSangre, Arg.Any<CancellationToken>())
            .Returns("token-vencido", "token-renovado");

        var cliente = CrearCliente(handler, gestorToken, repositorio);
        var uidOrigen = Guid.NewGuid();
        var registro = new SolicitudExternaRegistro
        {
            Modulo = DepartamentoExterno.BancoDeSangre,
            UidOrigen = uidOrigen,
            PacienteUuid = Guid.NewGuid()
        };

        var (actualizado, _) = await cliente.EnviarAsync(registro, new PayloadPrueba(uidOrigen, registro.PacienteUuid!.Value));

        gestorToken.Received(1).InvalidarToken(DepartamentoExterno.BancoDeSangre);
        Assert.Equal(["Bearer token-vencido", "Bearer token-renovado"], handler.AuthorizationRecibidos);
        Assert.Equal("BS-002", actualizado.FolioExterno);
    }

    [Fact]
    public async Task EnviarConRegistroPrevio_SiFallaTodosLosIntentos_MarcaPendienteParaReintentoEnMongo()
    {
        var repositorio = Substitute.For<ISolicitudExternaRepositorio>();
        repositorio.ObtenerOCrearAntesDeEnviarAsync(Arg.Any<SolicitudExternaRegistro>(), Arg.Any<CancellationToken>())
            .Returns(call => call.Arg<SolicitudExternaRegistro>());

        var handler = new SecuenciaHandler(
            _ => new HttpResponseMessage(HttpStatusCode.BadGateway),
            _ => new HttpResponseMessage(HttpStatusCode.BadGateway),
            _ => new HttpResponseMessage(HttpStatusCode.BadGateway));

        var gestorToken = Substitute.For<IGestorTokenModuloExterno>();
        gestorToken.ObtenerTokenAsync(DepartamentoExterno.BancoDeSangre, Arg.Any<CancellationToken>())
            .Returns("token-ok");

        var cliente = CrearCliente(handler, gestorToken, repositorio);
        var uidOrigen = Guid.NewGuid();
        var registro = new SolicitudExternaRegistro
        {
            Modulo = DepartamentoExterno.BancoDeSangre,
            UidOrigen = uidOrigen
        };

        await Assert.ThrowsAsync<ModuloExternoHttpException>(() =>
            cliente.EnviarAsync(registro, new PayloadPrueba(uidOrigen, Guid.NewGuid())));

        await repositorio.Received(1).RegistrarResultadoEnvioAsync(
            registro.Id,
            Arg.Is<string?>(s => s == null),
            EstadoSolicitudExternaRegistro.Pendiente,
            Arg.Is<string?>(s => s == null),
            Arg.Is<string?>(s => !string.IsNullOrWhiteSpace(s)),
            Arg.Any<DateTimeOffset>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public void ParsearErroresJson_SoportaListaDeTextosYListaDeObjetosCodeDetail()
    {
        var listaTextos = ClienteModuloExternoHttpBase.ParsearErroresJson("[\"Error 1\",\"Error 2\"]");
        Assert.Equal(2, listaTextos.Count);
        Assert.Equal("Error 1", listaTextos[0].Detail);

        var envueltoObjetos = ClienteModuloExternoHttpBase.ParsearErroresJson(
            "{\"errors\":[{\"code\":\"SIN_EXISTENCIA\",\"detail\":\"No hay unidades disponibles\"}]}");
        Assert.Single(envueltoObjetos);
        Assert.Equal("SIN_EXISTENCIA", envueltoObjetos[0].Code);
        Assert.Equal("No hay unidades disponibles", envueltoObjetos[0].Detail);

        var arregloObjetos = ClienteModuloExternoHttpBase.ParsearErroresJson(
            "[{\"code\":\"VAL_01\",\"detail\":\"Campo inválido\"}]");
        Assert.Single(arregloObjetos);
        Assert.Equal("VAL_01", arregloObjetos[0].Code);
    }

    [Fact]
    public async Task ConsultarGetAsync_RetornaDtoEn200YNullEn404()
    {
        var repositorio = Substitute.For<ISolicitudExternaRepositorio>();
        var gestorToken = Substitute.For<IGestorTokenModuloExterno>();
        gestorToken.ObtenerTokenAsync(DepartamentoExterno.BancoDeSangre, Arg.Any<CancellationToken>())
            .Returns("token-ok");

        var handler = new SecuenciaHandler(
            _ => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{\"folio\":\"BS-777\",\"estado\":\"entregada\"}", Encoding.UTF8, "application/json")
            },
            _ => new HttpResponseMessage(HttpStatusCode.NotFound));

        var cliente = CrearCliente(handler, gestorToken, repositorio);

        var ok = await cliente.ConsultarAsync("BS-777");
        var noEncontrado = await cliente.ConsultarAsync("BS-NO-EXISTE");

        Assert.NotNull(ok);
        Assert.Equal("BS-777", ok.Folio);
        Assert.Equal("entregada", ok.Estado);
        Assert.Null(noEncontrado);
    }

    private static ClientePrueba CrearCliente(
        HttpMessageHandler handler,
        IGestorTokenModuloExterno gestorToken,
        ISolicitudExternaRepositorio repositorio)
    {
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(ClienteModuloExternoHttpBase.NombreHttpClientSalida)
            .Returns(_ => new HttpClient(handler, disposeHandler: false));

        var opciones = new OpcionesModulosExternos
        {
            Modulos =
            {
                [nameof(DepartamentoExterno.BancoDeSangre)] = new OpcionesModuloExterno
                {
                    BaseUrl = "http://banco-sangre-api:8080",
                    TimeoutSegundos = 5,
                    MaxReintentos = 2
                }
            }
        };

        var monitor = Substitute.For<IOptionsMonitor<OpcionesModulosExternos>>();
        monitor.CurrentValue.Returns(opciones);

        return new ClientePrueba(factory, gestorToken, repositorio, monitor);
    }
}
