using Microsoft.AspNetCore.Http;
using NSubstitute;
using Urgencias.Application.CasosUso.Sangre.ActualizarSolicitudSangre;
using Urgencias.Application.CasosUso.Sangre.ConsultarDisponibilidadSangre;
using Urgencias.Application.CasosUso.Sangre.SolicitarAdicionalesSangre;
using Urgencias.Application.CasosUso.Sangre.SolicitarSangreEstabilizacion;
using Urgencias.Application.Comun;
using Urgencias.Domain.Enums;
using Urgencias.Web.Controllers;
using Xunit;
using static Urgencias.Tests.Controladores.ControladorPruebas;

namespace Urgencias.Tests.Controladores;

public sealed class SangreControllerTests
{
    private const string FolioBanco = "BS-20261211-0001";

    private static readonly SolicitarSangreEstabilizacionCommand Solicitud =
        new(Folio, ComponenteSanguineo.Eritrocitos, 2, PrioridadSangre.Urgente);

    private static readonly ActualizarSolicitudSangreCommand Actualizacion = new(Folio, FolioBanco);

    private static Resultado<SolicitudSangreResponse> SolicitudCreada(bool pendienteEnvio) =>
        Resultado<SolicitudSangreResponse>.Ok(new SolicitudSangreResponse(
            Folio, Guid.NewGuid(), FolioBanco, "ERITROCITOS", 2, 0, 2, "recibida", pendienteEnvio, []));

    [Fact]
    public async Task Solicitar_EnviadaABanco_Devuelve201()
    {
        var controller = new SangreController(SenderQueResponde(SolicitudCreada(pendienteEnvio: false)));

        var respuesta = await controller.Solicitar(Solicitud, CancellationToken.None);

        Assert.Equal(StatusCodes.Status201Created, CodigoHttp(respuesta));
    }

    [Fact]
    public async Task Solicitar_PendienteDeEnvio_Devuelve202()
    {
        var controller = new SangreController(SenderQueResponde(SolicitudCreada(pendienteEnvio: true)));

        var respuesta = await controller.Solicitar(Solicitud, CancellationToken.None);

        Assert.Equal(StatusCodes.Status202Accepted, CodigoHttp(respuesta));
    }

    [Fact]
    public async Task Solicitar_SolicitudExistente_Devuelve409()
    {
        var controller = new SangreController(SenderQueResponde(Fallo<SolicitudSangreResponse>("SOLICITUD_SANGRE_EXISTENTE")));

        var respuesta = await controller.Solicitar(Solicitud, CancellationToken.None);

        Assert.Equal(StatusCodes.Status409Conflict, CodigoHttp(respuesta));
    }

    [Fact]
    public async Task SolicitarAdicionales_ConExito_Devuelve200()
    {
        var controller = new SangreController(SenderQueResponde(SolicitudCreada(pendienteEnvio: false)));

        var respuesta = await controller.SolicitarAdicionales(
            new SolicitarAdicionalesSangreCommand(Folio, FolioBanco, 1), CancellationToken.None);

        Assert.Equal(StatusCodes.Status200OK, CodigoHttp(respuesta));
    }

    [Fact]
    public async Task SolicitarAdicionales_SolicitudCerrada_Devuelve409()
    {
        var controller = new SangreController(SenderQueResponde(Fallo<SolicitudSangreResponse>("SOLICITUD_SANGRE_CERRADA")));

        var respuesta = await controller.SolicitarAdicionales(
            new SolicitarAdicionalesSangreCommand(Folio, FolioBanco, 1), CancellationToken.None);

        Assert.Equal(StatusCodes.Status409Conflict, CodigoHttp(respuesta));
    }

    [Fact]
    public async Task Actualizar_ConExito_Devuelve200()
    {
        var controller = new SangreController(SenderQueResponde(SolicitudCreada(pendienteEnvio: false)));

        var respuesta = await controller.Actualizar(Actualizacion, CancellationToken.None);

        Assert.Equal(StatusCodes.Status200OK, CodigoHttp(respuesta));
    }

    [Theory]
    [InlineData("FOLIO_NO_ENCONTRADO", StatusCodes.Status404NotFound)]
    [InlineData("SOLICITUD_SANGRE_NO_ENCONTRADA", StatusCodes.Status404NotFound)]
    [InlineData("INGRESO_NO_ACTIVO", StatusCodes.Status409Conflict)]
    [InlineData("TRIAGE_PENDIENTE", StatusCodes.Status409Conflict)]
    [InlineData("SOLICITUD_SANGRE_EXISTENTE", StatusCodes.Status409Conflict)]
    [InlineData("SOLICITUD_SANGRE_PENDIENTE", StatusCodes.Status409Conflict)]
    [InlineData("SOLICITUD_SANGRE_CERRADA", StatusCodes.Status409Conflict)]
    [InlineData("BANCO_NO_DISPONIBLE", StatusCodes.Status503ServiceUnavailable)]
    [InlineData("BANCO_RECHAZO_SOLICITUD", StatusCodes.Status422UnprocessableEntity)]
    public async Task Actualizar_ConFallo_MapeaCodigoDeNegocioAHttp(string codigo, int esperado)
    {
        var controller = new SangreController(SenderQueResponde(Fallo<SolicitudSangreResponse>(codigo)));

        var respuesta = await controller.Actualizar(Actualizacion, CancellationToken.None);

        Assert.Equal(esperado, CodigoHttp(respuesta));
        var error = ErrorUnico(respuesta);
        Assert.Equal(codigo, error.Code);
        Assert.Equal(Detalle, error.Detail);
    }

    [Fact]
    public async Task Actualizar_FalloSinCodigo_UsaErrorGenerico()
    {
        var controller = new SangreController(SenderQueResponde(FalloSinDetalle<SolicitudSangreResponse>()));

        var respuesta = await controller.Actualizar(Actualizacion, CancellationToken.None);

        Assert.Equal(StatusCodes.Status422UnprocessableEntity, CodigoHttp(respuesta));
        Assert.Equal("ERROR_BANCO_SANGRE", ErrorUnico(respuesta).Code);
    }

    [Fact]
    public async Task ConsultarDisponibilidad_EnviaFolioYComponenteYDevuelve200()
    {
        var sender = SenderQueResponde(ExitoSinValor<DisponibilidadSangreResponse>());
        var controller = new SangreController(sender);

        var respuesta = await controller.ConsultarDisponibilidad(Folio, ComponenteSanguineo.Plaquetas, CancellationToken.None);

        Assert.Equal(StatusCodes.Status200OK, CodigoHttp(respuesta));
        await sender.Received(1).Send(
            Arg.Is<ConsultarDisponibilidadSangreQuery>(q => q.Folio == Folio && q.Componente == ComponenteSanguineo.Plaquetas),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ConsultarDisponibilidad_BancoCaido_Devuelve503()
    {
        var controller = new SangreController(SenderQueResponde(Fallo<DisponibilidadSangreResponse>("BANCO_NO_DISPONIBLE")));

        var respuesta = await controller.ConsultarDisponibilidad(Folio, ComponenteSanguineo.Eritrocitos, CancellationToken.None);

        Assert.Equal(StatusCodes.Status503ServiceUnavailable, CodigoHttp(respuesta));
    }
}
