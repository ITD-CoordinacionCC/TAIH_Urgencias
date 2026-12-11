using Microsoft.AspNetCore.Http;
using NSubstitute;
using Urgencias.Application.CasosUso.Valoracion.BuscarDiagnosticosCie10;
using Urgencias.Application.CasosUso.Valoracion.IniciarValoracionMedica;
using Urgencias.Application.CasosUso.Valoracion.RegistrarDiagnostico;
using Urgencias.Application.CasosUso.Valoracion.RegistrarNotaInicial;
using Urgencias.Application.Comun;
using Urgencias.Domain.Enums;
using Urgencias.Web.Controllers;
using Xunit;
using static Urgencias.Tests.Controladores.ControladorPruebas;

namespace Urgencias.Tests.Controladores;

public sealed class ValoracionControllerTests
{
    private static readonly RegistrarDiagnosticoCommand Diagnostico =
        new(Folio, "I21.9", TipoDiagnostico.Principal, CertezaDiagnostico.Definitivo);

    private static readonly RegistrarNotaInicialCommand NotaInicial =
        new(Folio, "Dolor torácico de 2 horas", "TA 150/90, diaforético", "Monitoreo y ECG", "Reservado");

    [Fact]
    public async Task IniciarValoracion_ConExito_Devuelve200()
    {
        var controller = new ValoracionController(SenderQueResponde(ExitoSinValor<IniciarValoracionMedicaResponse>()));

        var respuesta = await controller.IniciarValoracion(new IniciarValoracionMedicaCommand(Folio), CancellationToken.None);

        Assert.Equal(StatusCodes.Status200OK, CodigoHttp(respuesta));
    }

    [Theory]
    [InlineData("FOLIO_NO_ENCONTRADO", StatusCodes.Status404NotFound)]
    [InlineData("INGRESO_NO_ACTIVO", StatusCodes.Status409Conflict)]
    [InlineData("TRIAGE_PENDIENTE", StatusCodes.Status409Conflict)]
    [InlineData("VALORACION_YA_INICIADA", StatusCodes.Status409Conflict)]
    [InlineData("VALORACION_NO_INICIADA", StatusCodes.Status409Conflict)]
    [InlineData("DIAGNOSTICO_DUPLICADO", StatusCodes.Status409Conflict)]
    [InlineData("NOTA_INICIAL_YA_REGISTRADA", StatusCodes.Status409Conflict)]
    [InlineData("DIAGNOSTICO_REQUERIDO", StatusCodes.Status409Conflict)]
    [InlineData("DIAGNOSTICO_PRINCIPAL_YA_REGISTRADO", StatusCodes.Status409Conflict)]
    [InlineData("CIE10_NO_ENCONTRADO", StatusCodes.Status422UnprocessableEntity)]
    public async Task IniciarValoracion_ConFallo_MapeaCodigoDeNegocioAHttp(string codigo, int esperado)
    {
        var controller = new ValoracionController(SenderQueResponde(Fallo<IniciarValoracionMedicaResponse>(codigo)));

        var respuesta = await controller.IniciarValoracion(new IniciarValoracionMedicaCommand(Folio), CancellationToken.None);

        Assert.Equal(esperado, CodigoHttp(respuesta));
        var error = ErrorUnico(respuesta);
        Assert.Equal(codigo, error.Code);
        Assert.Equal(Detalle, error.Detail);
    }

    [Fact]
    public async Task IniciarValoracion_FalloSinCodigo_UsaErrorGenerico()
    {
        var controller = new ValoracionController(SenderQueResponde(FalloSinDetalle<IniciarValoracionMedicaResponse>()));

        var respuesta = await controller.IniciarValoracion(new IniciarValoracionMedicaCommand(Folio), CancellationToken.None);

        Assert.Equal(StatusCodes.Status422UnprocessableEntity, CodigoHttp(respuesta));
        var error = ErrorUnico(respuesta);
        Assert.Equal("ERROR_VALORACION", error.Code);
        Assert.False(string.IsNullOrWhiteSpace(error.Detail));
    }

    [Fact]
    public async Task RegistrarDiagnostico_ConExito_Devuelve201()
    {
        var controller = new ValoracionController(SenderQueResponde(ExitoSinValor<RegistrarDiagnosticoResponse>()));

        var respuesta = await controller.RegistrarDiagnostico(Diagnostico, CancellationToken.None);

        Assert.Equal(StatusCodes.Status201Created, CodigoHttp(respuesta));
    }

    [Fact]
    public async Task RegistrarDiagnostico_Duplicado_Devuelve409()
    {
        var controller = new ValoracionController(SenderQueResponde(Fallo<RegistrarDiagnosticoResponse>("DIAGNOSTICO_DUPLICADO")));

        var respuesta = await controller.RegistrarDiagnostico(Diagnostico, CancellationToken.None);

        Assert.Equal(StatusCodes.Status409Conflict, CodigoHttp(respuesta));
    }

    [Fact]
    public async Task RegistrarNotaInicial_ConExito_Devuelve201()
    {
        var controller = new ValoracionController(SenderQueResponde(ExitoSinValor<RegistrarNotaInicialResponse>()));

        var respuesta = await controller.RegistrarNotaInicial(NotaInicial, CancellationToken.None);

        Assert.Equal(StatusCodes.Status201Created, CodigoHttp(respuesta));
    }

    [Fact]
    public async Task RegistrarNotaInicial_FolioInexistente_Devuelve404()
    {
        var controller = new ValoracionController(SenderQueResponde(Fallo<RegistrarNotaInicialResponse>("FOLIO_NO_ENCONTRADO")));

        var respuesta = await controller.RegistrarNotaInicial(NotaInicial, CancellationToken.None);

        Assert.Equal(StatusCodes.Status404NotFound, CodigoHttp(respuesta));
    }

    [Fact]
    public async Task BuscarCie10_EnviaElTextoYDevuelve200()
    {
        IReadOnlyList<DiagnosticoCie10Dto> encontrados = [new("I21.9", "Infarto agudo del miocardio, sin otra especificación")];
        var sender = SenderQueResponde(Resultado<IReadOnlyList<DiagnosticoCie10Dto>>.Ok(encontrados));
        var controller = new ValoracionController(sender);

        var respuesta = await controller.BuscarCie10("infarto", CancellationToken.None);

        Assert.Equal(StatusCodes.Status200OK, CodigoHttp(respuesta));
        await sender.Received(1).Send(
            Arg.Is<BuscarDiagnosticosCie10Query>(q => q.Texto == "infarto"),
            Arg.Any<CancellationToken>());
    }
}
