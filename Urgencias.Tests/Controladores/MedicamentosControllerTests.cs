using Microsoft.AspNetCore.Http;
using NSubstitute;
using Urgencias.Application.CasosUso.Medicamentos.PrescribirMedicamento;
using Urgencias.Application.CasosUso.Medicamentos.RegistrarAdministracionMedicamento;
using Urgencias.Application.CasosUso.Medicamentos.ValidarAlergias;
using Urgencias.Application.Comun;
using Urgencias.Domain.Enums;
using Urgencias.Web.Controllers;
using Xunit;
using static Urgencias.Tests.Controladores.ControladorPruebas;

namespace Urgencias.Tests.Controladores;

public sealed class MedicamentosControllerTests
{
    private const string Medicamento = "Ketorolaco";

    private static readonly RegistrarAdministracionMedicamentoCommand Administracion =
        new(Folio, Medicamento, 30m, UnidadDosis.Mg, ViaAdministracion.Intravenosa, new DateTimeOffset(2026, 12, 11, 10, 0, 0, TimeSpan.FromHours(-6)));

    private static readonly PrescribirMedicamentoCommand Receta =
        new(Folio, [new PartidaPrescripcion("010.000.3417.00", "30 mg", ViaAdministracion.Intravenosa, "Cada 8 horas", 3)]);

    private static Resultado<PrescribirMedicamentoResponse> RecetaEmitida(bool pendienteEnvio) =>
        Resultado<PrescribirMedicamentoResponse>.Ok(new PrescribirMedicamentoResponse(
            Guid.NewGuid(), Folio, "FAR-20261211-0001", "RECIBIDA", pendienteEnvio, [], true, [], []));

    [Fact]
    public async Task RegistrarAdministracion_ConExito_Devuelve201()
    {
        var controller = new MedicamentosController(SenderQueResponde(ExitoSinValor<RegistrarAdministracionMedicamentoResponse>()));

        var respuesta = await controller.RegistrarAdministracion(Administracion, CancellationToken.None);

        Assert.Equal(StatusCodes.Status201Created, CodigoHttp(respuesta));
    }

    [Fact]
    public async Task RegistrarAdministracion_IngresoNoActivo_Devuelve409()
    {
        var controller = new MedicamentosController(SenderQueResponde(Fallo<RegistrarAdministracionMedicamentoResponse>("INGRESO_NO_ACTIVO")));

        var respuesta = await controller.RegistrarAdministracion(Administracion, CancellationToken.None);

        Assert.Equal(StatusCodes.Status409Conflict, CodigoHttp(respuesta));
    }

    [Fact]
    public async Task ValidarAlergias_EnviaFolioYMedicamentoYDevuelve200()
    {
        var sender = SenderQueResponde(ExitoSinValor<ValidarAlergiasResponse>());
        var controller = new MedicamentosController(sender);

        var respuesta = await controller.ValidarAlergias(Folio, Medicamento, CancellationToken.None);

        Assert.Equal(StatusCodes.Status200OK, CodigoHttp(respuesta));
        await sender.Received(1).Send(
            Arg.Is<ValidarAlergiasQuery>(q => q.Folio == Folio && q.Medicamento == Medicamento),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ValidarAlergias_FolioInexistente_Devuelve404()
    {
        var controller = new MedicamentosController(SenderQueResponde(Fallo<ValidarAlergiasResponse>("FOLIO_NO_ENCONTRADO")));

        var respuesta = await controller.ValidarAlergias(Folio, Medicamento, CancellationToken.None);

        Assert.Equal(StatusCodes.Status404NotFound, CodigoHttp(respuesta));
    }

    [Fact]
    public async Task Prescribir_EnviadaAFarmacia_Devuelve201()
    {
        var controller = new MedicamentosController(SenderQueResponde(RecetaEmitida(pendienteEnvio: false)));

        var respuesta = await controller.Prescribir(Receta, CancellationToken.None);

        Assert.Equal(StatusCodes.Status201Created, CodigoHttp(respuesta));
    }

    [Fact]
    public async Task Prescribir_PendienteDeEnvio_Devuelve202()
    {
        var controller = new MedicamentosController(SenderQueResponde(RecetaEmitida(pendienteEnvio: true)));

        var respuesta = await controller.Prescribir(Receta, CancellationToken.None);

        Assert.Equal(StatusCodes.Status202Accepted, CodigoHttp(respuesta));
    }

    [Theory]
    [InlineData("FOLIO_NO_ENCONTRADO", StatusCodes.Status404NotFound)]
    [InlineData("INGRESO_NO_ACTIVO", StatusCodes.Status409Conflict)]
    [InlineData("VALORACION_NO_INICIADA", StatusCodes.Status409Conflict)]
    [InlineData("ALERGIA_DETECTADA", StatusCodes.Status409Conflict)]
    [InlineData("FARMACIA_NO_DISPONIBLE", StatusCodes.Status503ServiceUnavailable)]
    [InlineData("FARMACIA_RECHAZO_RECETA", StatusCodes.Status422UnprocessableEntity)]
    [InlineData("CLAVE_NO_EN_CUADRO_BASICO", StatusCodes.Status422UnprocessableEntity)]
    public async Task Prescribir_ConFallo_MapeaCodigoDeNegocioAHttp(string codigo, int esperado)
    {
        var controller = new MedicamentosController(SenderQueResponde(Fallo<PrescribirMedicamentoResponse>(codigo)));

        var respuesta = await controller.Prescribir(Receta, CancellationToken.None);

        Assert.Equal(esperado, CodigoHttp(respuesta));
        var error = ErrorUnico(respuesta);
        Assert.Equal(codigo, error.Code);
        Assert.Equal(Detalle, error.Detail);
    }

    [Fact]
    public async Task Prescribir_FalloSinCodigo_UsaErrorGenerico()
    {
        var controller = new MedicamentosController(SenderQueResponde(FalloSinDetalle<PrescribirMedicamentoResponse>()));

        var respuesta = await controller.Prescribir(Receta, CancellationToken.None);

        Assert.Equal(StatusCodes.Status422UnprocessableEntity, CodigoHttp(respuesta));
        Assert.Equal("ERROR_MEDICAMENTOS", ErrorUnico(respuesta).Code);
    }
}
