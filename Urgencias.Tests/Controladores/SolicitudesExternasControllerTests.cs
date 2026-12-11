using Microsoft.AspNetCore.Http;
using NSubstitute;
using Urgencias.Application.CasosUso.SolicitudesExternas.ActualizarEstadoSolicitudes;
using Urgencias.Web.Controllers;
using Xunit;
using static Urgencias.Tests.Controladores.ControladorPruebas;

namespace Urgencias.Tests.Controladores;

public sealed class SolicitudesExternasControllerTests
{
    [Fact]
    public async Task Actualizar_EnviaElFolioDeLaRutaYDevuelve200()
    {
        var sender = SenderQueResponde(ExitoSinValor<EstadoSolicitudesResponse>());
        var controller = new SolicitudesExternasController(sender);

        var respuesta = await controller.Actualizar(Folio, CancellationToken.None);

        Assert.Equal(StatusCodes.Status200OK, CodigoHttp(respuesta));
        await sender.Received(1).Send(
            Arg.Is<ActualizarEstadoSolicitudesCommand>(c => c.Folio == Folio),
            Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("FOLIO_NO_ENCONTRADO", StatusCodes.Status404NotFound)]
    [InlineData("SIN_SOLICITUDES", StatusCodes.Status422UnprocessableEntity)]
    public async Task Actualizar_ConFallo_MapeaCodigoDeNegocioAHttp(string codigo, int esperado)
    {
        var controller = new SolicitudesExternasController(SenderQueResponde(Fallo<EstadoSolicitudesResponse>(codigo)));

        var respuesta = await controller.Actualizar(Folio, CancellationToken.None);

        Assert.Equal(esperado, CodigoHttp(respuesta));
        var error = ErrorUnico(respuesta);
        Assert.Equal(codigo, error.Code);
        Assert.Equal(Detalle, error.Detail);
    }

    [Fact]
    public async Task Actualizar_FalloSinCodigo_UsaErrorGenerico()
    {
        var controller = new SolicitudesExternasController(SenderQueResponde(FalloSinDetalle<EstadoSolicitudesResponse>()));

        var respuesta = await controller.Actualizar(Folio, CancellationToken.None);

        Assert.Equal(StatusCodes.Status422UnprocessableEntity, CodigoHttp(respuesta));
        var error = ErrorUnico(respuesta);
        Assert.Equal("ERROR_SOLICITUDES_EXTERNAS", error.Code);
        Assert.False(string.IsNullOrWhiteSpace(error.Detail));
    }
}
