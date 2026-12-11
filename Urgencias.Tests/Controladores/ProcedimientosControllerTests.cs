using Microsoft.AspNetCore.Http;
using Urgencias.Application.CasosUso.Procedimientos.RegistrarProcedimiento;
using Urgencias.Domain.Enums;
using Urgencias.Web.Controllers;
using Xunit;
using static Urgencias.Tests.Controladores.ControladorPruebas;

namespace Urgencias.Tests.Controladores;

public sealed class ProcedimientosControllerTests
{
    private static readonly RegistrarProcedimientoCommand Procedimiento =
        new(Folio, TipoProcedimiento.Sutura, RegionAnatomica: "Antebrazo izquierdo");

    [Fact]
    public async Task RegistrarProcedimiento_ConExito_Devuelve201()
    {
        var controller = new ProcedimientosController(SenderQueResponde(ExitoSinValor<RegistrarProcedimientoResponse>()));

        var respuesta = await controller.RegistrarProcedimiento(Procedimiento, CancellationToken.None);

        Assert.Equal(StatusCodes.Status201Created, CodigoHttp(respuesta));
    }

    [Theory]
    [InlineData("FOLIO_NO_ENCONTRADO", StatusCodes.Status404NotFound)]
    [InlineData("INGRESO_NO_ACTIVO", StatusCodes.Status409Conflict)]
    [InlineData("VALORACION_NO_INICIADA", StatusCodes.Status409Conflict)]
    [InlineData("DESCRIPCION_REQUERIDA", StatusCodes.Status422UnprocessableEntity)]
    public async Task RegistrarProcedimiento_ConFallo_MapeaCodigoDeNegocioAHttp(string codigo, int esperado)
    {
        var controller = new ProcedimientosController(SenderQueResponde(Fallo<RegistrarProcedimientoResponse>(codigo)));

        var respuesta = await controller.RegistrarProcedimiento(Procedimiento, CancellationToken.None);

        Assert.Equal(esperado, CodigoHttp(respuesta));
        var error = ErrorUnico(respuesta);
        Assert.Equal(codigo, error.Code);
        Assert.Equal(Detalle, error.Detail);
    }

    [Fact]
    public async Task RegistrarProcedimiento_FalloSinCodigo_UsaErrorGenerico()
    {
        var controller = new ProcedimientosController(SenderQueResponde(FalloSinDetalle<RegistrarProcedimientoResponse>()));

        var respuesta = await controller.RegistrarProcedimiento(Procedimiento, CancellationToken.None);

        Assert.Equal(StatusCodes.Status422UnprocessableEntity, CodigoHttp(respuesta));
        Assert.Equal("ERROR_PROCEDIMIENTO", ErrorUnico(respuesta).Code);
    }
}
