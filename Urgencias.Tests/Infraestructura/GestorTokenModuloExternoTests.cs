using System.Net;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using Urgencias.Domain.Enums;
using Urgencias.Infrastructure.ModulosExternos.Http;
using Xunit;

namespace Urgencias.Tests.Infraestructura;

public sealed class GestorTokenModuloExternoTests
{
    private sealed class FakeTimeProvider : TimeProvider
    {
        private DateTimeOffset _ahora;
        public FakeTimeProvider(DateTimeOffset inicio) => _ahora = inicio;
        public override DateTimeOffset GetUtcNow() => _ahora;
        public void Avanzar(TimeSpan delta) => _ahora = _ahora.Add(delta);
    }

    private sealed class HandlerSimulado : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _responder;
        public int Llamadas { get; private set; }

        public HandlerSimulado(Func<HttpRequestMessage, HttpResponseMessage> responder) => _responder = responder;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Llamadas++;
            return Task.FromResult(_responder(request));
        }
    }

    [Fact]
    public async Task ObtenerTokenAsync_GuardaEnCacheYRenuevaAlExpirar()
    {
        var reloj = new FakeTimeProvider(new DateTimeOffset(2026, 12, 10, 0, 0, 0, TimeSpan.Zero));
        var contador = 0;

        var handler = new HandlerSimulado(_ =>
        {
            contador++;
            var json = $"{{\"access_token\":\"tok-{contador}\",\"expires_in\":120}}";
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            };
        });

        var gestor = CrearGestor(handler, reloj);

        var t1 = await gestor.ObtenerTokenAsync(DepartamentoExterno.Quirofano);
        var t2 = await gestor.ObtenerTokenAsync(DepartamentoExterno.Quirofano);

        Assert.Equal("tok-1", t1);
        Assert.Equal("tok-1", t2);
        Assert.Equal(1, handler.Llamadas);

        // Avanzamos 95s (quedan 25s < margen de renovación de 30s) -> debe renovar automáticamente.
        reloj.Avanzar(TimeSpan.FromSeconds(95));
        var t3 = await gestor.ObtenerTokenAsync(DepartamentoExterno.Quirofano);

        Assert.Equal("tok-2", t3);
        Assert.Equal(2, handler.Llamadas);
    }

    [Fact]
    public async Task InvalidarToken_FuerzaSolicitarTokenNuevo()
    {
        var reloj = new FakeTimeProvider(DateTimeOffset.UtcNow);
        var contador = 0;
        var handler = new HandlerSimulado(_ =>
        {
            contador++;
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent($"{{\"access_token\":\"tok-{contador}\",\"expires_in\":600}}", Encoding.UTF8, "application/json")
            };
        });

        var gestor = CrearGestor(handler, reloj);

        var t1 = await gestor.ObtenerTokenAsync(DepartamentoExterno.Quirofano);
        gestor.InvalidarToken(DepartamentoExterno.Quirofano);
        var t2 = await gestor.ObtenerTokenAsync(DepartamentoExterno.Quirofano);

        Assert.Equal("tok-1", t1);
        Assert.Equal("tok-2", t2);
        Assert.Equal(2, handler.Llamadas);
    }

    [Fact]
    public void OpcionesModuloExterno_TimeoutEfectivoNuncaExcedeCincoSegundos()
    {
        var opciones = new OpcionesModuloExterno { TimeoutSegundos = 30 };
        Assert.Equal(TimeSpan.FromSeconds(5), opciones.ObtenerTimeoutEfectivo());
    }

    private static GestorTokenModuloExterno CrearGestor(HttpMessageHandler handler, TimeProvider reloj)
    {
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(GestorTokenModuloExterno.NombreHttpClientTokens)
            .Returns(_ => new HttpClient(handler, disposeHandler: false));

        var opciones = new OpcionesModulosExternos
        {
            Modulos =
            {
                [nameof(DepartamentoExterno.Quirofano)] = new OpcionesModuloExterno
                {
                    BaseUrl = "http://quirofano-api:8080",
                    TokenUrl = "/oauth/token",
                    ClientId = "urgencias-test",
                    ClientSecret = "secreto-solo-en-test",
                    TimeoutSegundos = 5
                }
            }
        };

        var monitor = Substitute.For<IOptionsMonitor<OpcionesModulosExternos>>();
        monitor.CurrentValue.Returns(opciones);

        return new GestorTokenModuloExterno(factory, monitor, NullLogger<GestorTokenModuloExterno>.Instance, reloj);
    }
}
