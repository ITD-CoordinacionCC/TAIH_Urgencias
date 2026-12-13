using System.Net;
using System.Text.Json;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Urgencias.Application.CasosUso.Insumos.ConfirmarAlertaInsumo;
using Urgencias.Application.CasosUso.Insumos.ConsultarAlertasInsumos;
using Urgencias.Application.Comun.Seguridad;
using Urgencias.Application.ModulosExternos;
using Urgencias.Infrastructure.ModulosExternos.Http;
using Xunit;

namespace Urgencias.Tests.CasosUso;

/// <summary>Alertas de insumos de Almacén en el tablero y acuse a nombre de la enfermera (Persona C).</summary>
public sealed class AlertasInsumosTests
{
    private static readonly Guid EnfermeraUuid = Guid.Parse("6f1d2c3b-0a4e-4b5f-8c6d-7e8f9a0b1c22");

    private readonly IAlmacenAlertasCliente _almacen = Substitute.For<IAlmacenAlertasCliente>();
    private readonly IUsuarioActual _usuario = Substitute.For<IUsuarioActual>();
    private readonly ITokenUsuarioActual _token = Substitute.For<ITokenUsuarioActual>();

    public AlertasInsumosTests()
    {
        _usuario.PersonalUuid.Returns(EnfermeraUuid);
        _token.ObtenerAccessTokenAsync().Returns("jwt-de-la-enfermera");
    }

    private ConfirmarAlertaInsumoHandler Confirmar() => new(_almacen, _usuario, _token);

    [Fact]
    public async Task Confirmar_MandaSuPersonalUuidYSuPropioToken()
    {
        var resultado = await Confirmar().Handle(new ConfirmarAlertaInsumoCommand("ALR-0001"), CancellationToken.None);

        Assert.True(resultado.Exito);
        await _almacen.Received(1).AcusarAlertaAsync("ALR-0001", EnfermeraUuid, "jwt-de-la-enfermera", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Confirmar_SinPersonalUuid_NoLlamaAAlmacen()
    {
        _usuario.PersonalUuid.Returns((Guid?)null);

        var resultado = await Confirmar().Handle(new ConfirmarAlertaInsumoCommand("ALR-0001"), CancellationToken.None);

        Assert.Equal("PERSONAL_SIN_IDENTIFICADOR", resultado.CodigoError);
        await _almacen.DidNotReceiveWithAnyArgs().AcusarAlertaAsync(default!, Guid.Empty, default, default);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, "ALMACEN_TOKEN_RECHAZADO")]
    [InlineData(HttpStatusCode.Forbidden, "ALMACEN_TOKEN_RECHAZADO")]
    [InlineData(HttpStatusCode.NotFound, "ALMACEN_RECHAZO_ACUSE")]
    [InlineData(HttpStatusCode.ServiceUnavailable, "ALMACEN_NO_DISPONIBLE")]
    public async Task Confirmar_ErroresDeAlmacen_SeTraducenParaElUsuario(HttpStatusCode status, string codigo)
    {
        _almacen.AcusarAlertaAsync(default!, Guid.Empty, default, default)
            .ThrowsAsyncForAnyArgs(new HttpRequestException("error", null, status));

        var resultado = await Confirmar().Handle(new ConfirmarAlertaInsumoCommand("ALR-0001"), CancellationToken.None);

        Assert.Equal(codigo, resultado.CodigoError);
    }

    [Fact]
    public void Validator_IdConInyeccion_NoPasa()
    {
        var v = new ConfirmarAlertaInsumoValidator();

        Assert.False(v.Validate(new ConfirmarAlertaInsumoCommand("{\"$ne\":1}")).IsValid);
        Assert.False(v.Validate(new ConfirmarAlertaInsumoCommand("")).IsValid);
        Assert.True(v.Validate(new ConfirmarAlertaInsumoCommand("ALR-0001")).IsValid);
    }

    [Fact]
    public async Task Consultar_AlmacenCaido_DevuelveAlmacenNoDisponible()
    {
        _almacen.ListarAlertasPendientesAsync(Arg.Any<CancellationToken>()).ThrowsAsync(new HttpRequestException("caído"));

        var resultado = await new ConsultarAlertasInsumosHandler(_almacen).Handle(new ConsultarAlertasInsumosQuery(), CancellationToken.None);

        Assert.Equal("ALMACEN_NO_DISPONIBLE", resultado.CodigoError);
    }

    [Fact]
    public async Task Consultar_OrdenaDeLaMasRecienteALaMasAntigua()
    {
        _almacen.ListarAlertasPendientesAsync(Arg.Any<CancellationToken>()).Returns(new[]
        {
            new AlertaInsumoDto("A", "Gasas", "5", new DateTime(2026, 12, 10, 8, 0, 0, DateTimeKind.Unspecified)),
            new AlertaInsumoDto("B", "Guantes", "0", new DateTime(2026, 12, 10, 9, 0, 0, DateTimeKind.Unspecified))
        });

        var resultado = await new ConsultarAlertasInsumosHandler(_almacen).Handle(new ConsultarAlertasInsumosQuery(), CancellationToken.None);

        Assert.Equal("B", resultado.Valor![0].AlertaId);
    }

    [Theory]
    [InlineData("[]", 0)]
    [InlineData("""[{"id":"ALR-1","insumo":"Gasas estériles","disponibilidad":3,"fechaDeteccion":"2026-12-10T21:15:00"}]""", 1)]
    [InlineData("""{"data":[{"type":"alertaInsumo","id":"ALR-2","attributes":{"insumo":{"clave":"INS-010","nombre":"Catéter 18G"},"disponibilidad":{"cantidad":0,"estado":"AGOTADO"}}}]}""", 1)]
    public void LeerAlertas_AceptaListaDirectaYFormatoDataAttributes(string json, int esperadas)
    {
        using var doc = JsonDocument.Parse(json);

        var alertas = AlmacenAlertasClienteHttp.LeerAlertas(doc.RootElement);

        Assert.Equal(esperadas, alertas.Count);
        if (esperadas == 1)
        {
            Assert.False(string.IsNullOrWhiteSpace(alertas[0].Insumo));
            Assert.NotEqual("Insumo sin nombre", alertas[0].Insumo);
        }
    }
}
