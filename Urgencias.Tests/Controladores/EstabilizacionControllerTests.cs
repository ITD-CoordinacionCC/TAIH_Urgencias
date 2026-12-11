using Microsoft.AspNetCore.Http;
using Urgencias.Application.CasosUso.Estabilizacion.RegistrarManiobraEstabilizacion;
using Urgencias.Domain.Enums;
using Urgencias.Web.Controllers;
using Xunit;
using static Urgencias.Tests.Controladores.ControladorPruebas;

namespace Urgencias.Tests.Controladores;

public sealed class EstabilizacionControllerTests
{
    private static readonly RegistrarManiobraEstabilizacionCommand Maniobra =
        new(Folio,
            TipoManiobraEstabilizacion.Oxigenoterapia,
            new DateTimeOffset(2026, 12, 11, 9, 30, 0, TimeSpan.FromHours(-6)),
            ResultadoManiobra.Estabilizado);

    [Fact]
    public async Task RegistrarManiobra_ConExito_Devuelve201()
    {
        var controller = new EstabilizacionController(SenderQueResponde(ExitoSinValor<RegistrarManiobraEstabilizacionResponse>()));

        var respuesta = await controller.RegistrarManiobra(Maniobra, CancellationToken.None);

        Assert.Equal(StatusCodes.Status201Created, CodigoHttp(respuesta));
    }

    [Theory]
    [InlineData("FOLIO_NO_ENCONTRADO", StatusCodes.Status404NotFound)]
    [InlineData("INGRESO_NO_ACTIVO", StatusCodes.Status409Conflict)]
    [InlineData("FIN_ANTERIOR_A_INICIO", StatusCodes.Status422UnprocessableEntity)]
    public async Task RegistrarManiobra_ConFallo_MapeaCodigoDeNegocioAHttp(string codigo, int esperado)
    {
        var controller = new EstabilizacionController(SenderQueResponde(Fallo<RegistrarManiobraEstabilizacionResponse>(codigo)));

        var respuesta = await controller.RegistrarManiobra(Maniobra, CancellationToken.None);

        Assert.Equal(esperado, CodigoHttp(respuesta));
        var error = ErrorUnico(respuesta);
        Assert.Equal(codigo, error.Code);
        Assert.Equal(Detalle, error.Detail);
    }

    [Fact]
    public async Task RegistrarManiobra_FalloSinCodigo_UsaErrorGenerico()
    {
        var controller = new EstabilizacionController(SenderQueResponde(FalloSinDetalle<RegistrarManiobraEstabilizacionResponse>()));

        var respuesta = await controller.RegistrarManiobra(Maniobra, CancellationToken.None);

        Assert.Equal(StatusCodes.Status422UnprocessableEntity, CodigoHttp(respuesta));
        Assert.Equal("ERROR_ESTABILIZACION", ErrorUnico(respuesta).Code);
    }
}
