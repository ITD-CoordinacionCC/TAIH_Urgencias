using Microsoft.AspNetCore.Http;
using Urgencias.Application.CasosUso.Procedimientos.RegistrarConsentimientoInformado;
using Urgencias.Domain.Enums;
using Urgencias.Web.Controllers;
using Xunit;
using static Urgencias.Tests.Controladores.ControladorPruebas;

namespace Urgencias.Tests.Controladores;

public sealed class ConsentimientosControllerTests
{
    private static readonly RegistrarConsentimientoInformadoCommand Consentimiento =
        new(Folio,
            "SUTURA",
            "Sutura de herida en antebrazo izquierdo",
            "Riesgo de infección y cicatriz; beneficio: cierre de la herida",
            AutorizaContingencias: true,
            OtorganteConsentimiento.Paciente,
            "María López Hernández",
            "Testigo Uno",
            "Testigo Dos",
            Aceptado: true,
            FirmadoEnPapel: true);

    [Fact]
    public async Task Registrar_ConExito_Devuelve201()
    {
        var controller = new ConsentimientosController(SenderQueResponde(ExitoSinValor<RegistrarConsentimientoInformadoResponse>()));

        var respuesta = await controller.Registrar(Consentimiento, CancellationToken.None);

        Assert.Equal(StatusCodes.Status201Created, CodigoHttp(respuesta));
    }

    [Theory]
    [InlineData("FOLIO_NO_ENCONTRADO", StatusCodes.Status404NotFound)]
    [InlineData("INGRESO_NO_ACTIVO", StatusCodes.Status409Conflict)]
    [InlineData("VALORACION_NO_INICIADA", StatusCodes.Status409Conflict)]
    [InlineData("TESTIGOS_DUPLICADOS", StatusCodes.Status422UnprocessableEntity)]
    public async Task Registrar_ConFallo_MapeaCodigoDeNegocioAHttp(string codigo, int esperado)
    {
        var controller = new ConsentimientosController(SenderQueResponde(Fallo<RegistrarConsentimientoInformadoResponse>(codigo)));

        var respuesta = await controller.Registrar(Consentimiento, CancellationToken.None);

        Assert.Equal(esperado, CodigoHttp(respuesta));
        var error = ErrorUnico(respuesta);
        Assert.Equal(codigo, error.Code);
        Assert.Equal(Detalle, error.Detail);
    }

    [Fact]
    public async Task Registrar_FalloSinCodigo_UsaErrorGenerico()
    {
        var controller = new ConsentimientosController(SenderQueResponde(FalloSinDetalle<RegistrarConsentimientoInformadoResponse>()));

        var respuesta = await controller.Registrar(Consentimiento, CancellationToken.None);

        Assert.Equal(StatusCodes.Status422UnprocessableEntity, CodigoHttp(respuesta));
        var error = ErrorUnico(respuesta);
        Assert.Equal("ERROR_CONSENTIMIENTO", error.Code);
        Assert.False(string.IsNullOrWhiteSpace(error.Detail));
    }
}
