using Microsoft.AspNetCore.Http;
using Urgencias.Application.CasosUso.Atencion.ConsultarHistorialAtencion;
using Urgencias.Application.CasosUso.Atencion.RegistrarNotaEvolucion;
using Urgencias.Application.CasosUso.Egreso.ConsultarReporteAtencion;
using Urgencias.Application.CasosUso.Egreso.EgresarPaciente;
using Urgencias.Application.CasosUso.Egreso.ReenviarReporteAtencion;
using Urgencias.Application.Comun;
using Urgencias.Domain.Enums;
using Urgencias.Web.Controllers;
using Xunit;
using static Urgencias.Tests.Controladores.ControladorPruebas;

namespace Urgencias.Tests.Controladores;

/// <summary>CU26 a CU29 por API (Persona C): EgresoController y AtencionController.</summary>
public sealed class EgresoYAtencionControllerTests
{
    private static readonly EgresarPacienteCommand Egreso = new(Folio, TipoEgreso.AltaDomicilio, "Reposo");

    private static EgresarPacienteResponse RespuestaEgreso(string estadoEnvio) =>
        new(Folio, TipoEgreso.AltaDomicilio, DateTimeOffset.UtcNow, estadoEnvio, estadoEnvio == "ENVIADO" ? "EXP-2026-1" : null, null);

    // ---- Egreso ----

    [Theory]
    [InlineData("ENVIADO", StatusCodes.Status201Created)]
    [InlineData("PENDIENTE_ENVIO", StatusCodes.Status202Accepted)]
    [InlineData("RECHAZADO", StatusCodes.Status202Accepted)]
    public async Task Egresar_Exito_201SiExpedienteRecibio_202SiPendienteORechazado(string estadoEnvio, int esperado)
    {
        var controller = new EgresoController(SenderQueResponde(Resultado<EgresarPacienteResponse>.Ok(RespuestaEgreso(estadoEnvio))));

        var respuesta = await controller.Egresar(Egreso, CancellationToken.None);

        Assert.Equal(esperado, CodigoHttp(respuesta));
    }

    [Theory]
    [InlineData("FOLIO_NO_ENCONTRADO", StatusCodes.Status404NotFound)]
    [InlineData("INGRESO_NO_ACTIVO", StatusCodes.Status409Conflict)]
    [InlineData("VALORACION_NO_INICIADA", StatusCodes.Status409Conflict)]
    [InlineData("DIAGNOSTICO_REQUERIDO", StatusCodes.Status409Conflict)]
    [InlineData("CIE10_NO_ENCONTRADO", StatusCodes.Status422UnprocessableEntity)]
    public async Task Egresar_Fallo_MapeaCodigoAHttp(string codigo, int esperado)
    {
        var controller = new EgresoController(SenderQueResponde(Fallo<EgresarPacienteResponse>(codigo)));

        var respuesta = await controller.Egresar(Egreso, CancellationToken.None);

        Assert.Equal(esperado, CodigoHttp(respuesta));
        Assert.Equal(codigo, ErrorUnico(respuesta).Code);
    }

    [Theory]
    [InlineData("FOLIO_NO_ENCONTRADO", StatusCodes.Status404NotFound)]
    [InlineData("INGRESO_NO_EGRESADO", StatusCodes.Status409Conflict)]
    public async Task ConsultarReporte_Fallo_MapeaCodigoAHttp(string codigo, int esperado)
    {
        var controller = new EgresoController(SenderQueResponde(Fallo<ReporteAtencionConEnvioDto>(codigo)));

        var respuesta = await controller.ConsultarReporte(Folio, CancellationToken.None);

        Assert.Equal(esperado, CodigoHttp(respuesta));
    }

    [Fact]
    public async Task ConsultarReporte_ConExito_Devuelve200()
    {
        var controller = new EgresoController(SenderQueResponde(ExitoSinValor<ReporteAtencionConEnvioDto>()));

        var respuesta = await controller.ConsultarReporte(Folio, CancellationToken.None);

        Assert.Equal(StatusCodes.Status200OK, CodigoHttp(respuesta));
    }

    [Theory]
    [InlineData("REPORTE_YA_ENVIADO", StatusCodes.Status409Conflict)]
    [InlineData("INGRESO_NO_EGRESADO", StatusCodes.Status409Conflict)]
    [InlineData("FOLIO_NO_ENCONTRADO", StatusCodes.Status404NotFound)]
    public async Task ReenviarReporte_Fallo_MapeaCodigoAHttp(string codigo, int esperado)
    {
        var controller = new EgresoController(SenderQueResponde(Fallo<ReenviarReporteAtencionResponse>(codigo)));

        var respuesta = await controller.ReenviarReporte(Folio, CancellationToken.None);

        Assert.Equal(esperado, CodigoHttp(respuesta));
    }

    [Fact]
    public async Task ReenviarReporte_ConExito_Devuelve200()
    {
        var controller = new EgresoController(SenderQueResponde(
            Resultado<ReenviarReporteAtencionResponse>.Ok(new ReenviarReporteAtencionResponse(Folio, "ENVIADO", "EXP-2026-1", null))));

        var respuesta = await controller.ReenviarReporte(Folio, CancellationToken.None);

        Assert.Equal(StatusCodes.Status200OK, CodigoHttp(respuesta));
    }

    [Fact]
    public async Task Egreso_FalloSinCodigo_UsaErrorGenerico()
    {
        var controller = new EgresoController(SenderQueResponde(FalloSinDetalle<EgresarPacienteResponse>()));

        var respuesta = await controller.Egresar(Egreso, CancellationToken.None);

        Assert.Equal(StatusCodes.Status422UnprocessableEntity, CodigoHttp(respuesta));
        Assert.Equal("ERROR_EGRESO", ErrorUnico(respuesta).Code);
    }

    // ---- Atención ----

    [Fact]
    public async Task RegistrarNotaEvolucion_ConExito_Devuelve201()
    {
        var controller = new AtencionController(SenderQueResponde(ExitoSinValor<RegistrarNotaEvolucionResponse>()));

        var respuesta = await controller.RegistrarNotaEvolucion(
            new RegistrarNotaEvolucionCommand(Folio, "Mejoría", "Igual", "Bueno"), CancellationToken.None);

        Assert.Equal(StatusCodes.Status201Created, CodigoHttp(respuesta));
    }

    [Theory]
    [InlineData("FOLIO_NO_ENCONTRADO", StatusCodes.Status404NotFound)]
    [InlineData("INGRESO_NO_ACTIVO", StatusCodes.Status409Conflict)]
    [InlineData("VALORACION_NO_INICIADA", StatusCodes.Status409Conflict)]
    [InlineData("NOTA_INICIAL_REQUERIDA", StatusCodes.Status409Conflict)]
    [InlineData("OTRO_ERROR", StatusCodes.Status422UnprocessableEntity)]
    public async Task RegistrarNotaEvolucion_Fallo_MapeaCodigoAHttp(string codigo, int esperado)
    {
        var controller = new AtencionController(SenderQueResponde(Fallo<RegistrarNotaEvolucionResponse>(codigo)));

        var respuesta = await controller.RegistrarNotaEvolucion(
            new RegistrarNotaEvolucionCommand(Folio, "Mejoría", "Igual", "Bueno"), CancellationToken.None);

        Assert.Equal(esperado, CodigoHttp(respuesta));
    }

    [Fact]
    public async Task ConsultarHistorial_ConExito_Devuelve200()
    {
        var controller = new AtencionController(SenderQueResponde(ExitoSinValor<HistorialAtencionDto>()));

        var respuesta = await controller.ConsultarHistorial(Folio, CancellationToken.None);

        Assert.Equal(StatusCodes.Status200OK, CodigoHttp(respuesta));
    }

    [Fact]
    public async Task ConsultarHistorial_FolioInexistente_Devuelve404()
    {
        var controller = new AtencionController(SenderQueResponde(Fallo<HistorialAtencionDto>("FOLIO_NO_ENCONTRADO")));

        var respuesta = await controller.ConsultarHistorial(Folio, CancellationToken.None);

        Assert.Equal(StatusCodes.Status404NotFound, CodigoHttp(respuesta));
    }

    [Fact]
    public async Task Atencion_FalloSinCodigo_UsaErrorGenerico()
    {
        var controller = new AtencionController(SenderQueResponde(FalloSinDetalle<HistorialAtencionDto>()));

        var respuesta = await controller.ConsultarHistorial(Folio, CancellationToken.None);

        Assert.Equal(StatusCodes.Status422UnprocessableEntity, CodigoHttp(respuesta));
        Assert.Equal("ERROR_ATENCION", ErrorUnico(respuesta).Code);
    }
}
