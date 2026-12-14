using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Urgencias.Application.CasosUso.Traslado.EnviarSolicitudCirugia;
using Urgencias.Application.CasosUso.Traslado.EnviarSolicitudPiso;
using Urgencias.Application.Comun;
using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Domain.Enums;
using Urgencias.Web.Controllers;
using Xunit;
using static Urgencias.Tests.Controladores.ControladorPruebas;

namespace Urgencias.Tests.Controladores;

/// <summary>CU24 y CU25 por API (Persona C): códigos HTTP y contrato de error de TrasladoController.</summary>
public sealed class TrasladoControllerTests
{
    private static readonly EnviarSolicitudCirugiaCommand Cirugia =
        new(Folio, "PRC-001", "Apendicitis aguda", "K35.8", TipoCirugia.Urgente, false, null, null);

    private static readonly EnviarSolicitudPisoCommand Piso =
        new(Folio, ServicioDestinoPiso.Hospitalizacion, true, "Neumonía");

    private static EnviarSolicitudCirugiaResponse RespuestaCirugia(bool pendiente) =>
        new(Folio, Guid.NewGuid(), pendiente ? null : "QX-SOL-1", pendiente ? "PENDIENTE_ENVIO" : "SOLICITADA", pendiente, []);

    private static EnviarSolicitudPisoResponse RespuestaPiso(bool pendiente) =>
        new(Folio, Guid.NewGuid(), pendiente ? null : "PH-RC-1", pendiente ? "PENDIENTE_ENVIO" : "SOLICITADA", pendiente);

    // ---- Quirófano ----

    [Fact]
    public async Task ConsultarProcedimientos_ConExito_Devuelve200ConCatalogo()
    {
        IReadOnlyList<ProcedimientoQuirurgicoDto> catalogo = [new("PRC-001", "Apendicectomía", "Cirugía general", 60)];
        var controller = new TrasladoController(SenderQueResponde(Resultado<IReadOnlyList<ProcedimientoQuirurgicoDto>>.Ok(catalogo)));

        var respuesta = await controller.ConsultarProcedimientos(CancellationToken.None);

        Assert.Equal(StatusCodes.Status200OK, CodigoHttp(respuesta));
        Assert.Same(catalogo, Assert.IsType<OkObjectResult>(respuesta).Value);
    }

    [Fact]
    public async Task ConsultarProcedimientos_QuirofanoCaido_Devuelve503()
    {
        var controller = new TrasladoController(SenderQueResponde(Fallo<IReadOnlyList<ProcedimientoQuirurgicoDto>>("QUIROFANO_NO_DISPONIBLE")));

        var respuesta = await controller.ConsultarProcedimientos(CancellationToken.None);

        Assert.Equal(StatusCodes.Status503ServiceUnavailable, CodigoHttp(respuesta));
        Assert.Equal("QUIROFANO_NO_DISPONIBLE", ErrorUnico(respuesta).Code);
    }

    [Theory]
    [InlineData(false, StatusCodes.Status201Created)]
    [InlineData(true, StatusCodes.Status202Accepted)]
    public async Task EnviarSolicitudCirugia_Exito_201SiQuirofanoRespondio_202SiQuedoPendiente(bool pendiente, int esperado)
    {
        var controller = new TrasladoController(SenderQueResponde(
            Resultado<EnviarSolicitudCirugiaResponse>.Ok(RespuestaCirugia(pendiente))));

        var respuesta = await controller.EnviarSolicitudCirugia(Cirugia, CancellationToken.None);

        Assert.Equal(esperado, CodigoHttp(respuesta));
    }

    [Theory]
    [InlineData("FOLIO_NO_ENCONTRADO", StatusCodes.Status404NotFound)]
    [InlineData("INGRESO_NO_ACTIVO", StatusCodes.Status409Conflict)]
    [InlineData("TRASLADO_YA_SOLICITADO", StatusCodes.Status409Conflict)]
    [InlineData("QUIROFANO_RECHAZO_SOLICITUD", StatusCodes.Status422UnprocessableEntity)]
    [InlineData("MEDICO_SIN_IDENTIFICADOR", StatusCodes.Status422UnprocessableEntity)]
    public async Task EnviarSolicitudCirugia_Fallo_MapeaCodigoAHttp(string codigo, int esperado)
    {
        var controller = new TrasladoController(SenderQueResponde(Fallo<EnviarSolicitudCirugiaResponse>(codigo)));

        var respuesta = await controller.EnviarSolicitudCirugia(Cirugia, CancellationToken.None);

        Assert.Equal(esperado, CodigoHttp(respuesta));
        Assert.Equal(codigo, ErrorUnico(respuesta).Code);
        Assert.Equal(Detalle, ErrorUnico(respuesta).Detail);
    }

    [Theory]
    [InlineData("SOLICITUD_QUIROFANO_NO_ENCONTRADA", StatusCodes.Status404NotFound)]
    [InlineData("QUIROFANO_NO_DISPONIBLE", StatusCodes.Status503ServiceUnavailable)]
    public async Task ConsultarSolicitudCirugia_Fallo_MapeaCodigoAHttp(string codigo, int esperado)
    {
        var controller = new TrasladoController(SenderQueResponde(Fallo<EstadoSolicitudCirugiaDto>(codigo)));

        var respuesta = await controller.ConsultarSolicitudCirugia("QX-SOL-1", CancellationToken.None);

        Assert.Equal(esperado, CodigoHttp(respuesta));
    }

    [Fact]
    public async Task ConsultarSolicitudCirugia_ConExito_Devuelve200()
    {
        var controller = new TrasladoController(SenderQueResponde(ExitoSinValor<EstadoSolicitudCirugiaDto>()));

        var respuesta = await controller.ConsultarSolicitudCirugia("QX-SOL-1", CancellationToken.None);

        Assert.Equal(StatusCodes.Status200OK, CodigoHttp(respuesta));
    }

    // ---- Piso ----

    [Fact]
    public async Task ConsultarDisponibilidadPiso_ConExito_Devuelve200()
    {
        var controller = new TrasladoController(SenderQueResponde(
            Resultado<DisponibilidadPisoDto>.Ok(new DisponibilidadPisoDto(3, []))));

        var respuesta = await controller.ConsultarDisponibilidadPiso(CancellationToken.None);

        Assert.Equal(StatusCodes.Status200OK, CodigoHttp(respuesta));
    }

    [Fact]
    public async Task ConsultarDisponibilidadPiso_PisoCaido_Devuelve503()
    {
        var controller = new TrasladoController(SenderQueResponde(Fallo<DisponibilidadPisoDto>("PISO_NO_DISPONIBLE")));

        var respuesta = await controller.ConsultarDisponibilidadPiso(CancellationToken.None);

        Assert.Equal(StatusCodes.Status503ServiceUnavailable, CodigoHttp(respuesta));
    }

    [Theory]
    [InlineData(false, StatusCodes.Status201Created)]
    [InlineData(true, StatusCodes.Status202Accepted)]
    public async Task EnviarSolicitudPiso_Exito_201SiPisoRespondio_202SiQuedoPendiente(bool pendiente, int esperado)
    {
        var controller = new TrasladoController(SenderQueResponde(
            Resultado<EnviarSolicitudPisoResponse>.Ok(RespuestaPiso(pendiente))));

        var respuesta = await controller.EnviarSolicitudPiso(Piso, CancellationToken.None);

        Assert.Equal(esperado, CodigoHttp(respuesta));
    }

    [Theory]
    [InlineData("FOLIO_NO_ENCONTRADO", StatusCodes.Status404NotFound)]
    [InlineData("INGRESO_NO_ACTIVO", StatusCodes.Status409Conflict)]
    [InlineData("TRASLADO_YA_SOLICITADO", StatusCodes.Status409Conflict)]
    [InlineData("SIN_DIAGNOSTICO", StatusCodes.Status422UnprocessableEntity)]
    [InlineData("PISO_RECHAZO_SOLICITUD", StatusCodes.Status422UnprocessableEntity)]
    public async Task EnviarSolicitudPiso_Fallo_MapeaCodigoAHttp(string codigo, int esperado)
    {
        var controller = new TrasladoController(SenderQueResponde(Fallo<EnviarSolicitudPisoResponse>(codigo)));

        var respuesta = await controller.EnviarSolicitudPiso(Piso, CancellationToken.None);

        Assert.Equal(esperado, CodigoHttp(respuesta));
        Assert.Equal(codigo, ErrorUnico(respuesta).Code);
    }

    [Theory]
    [InlineData("SOLICITUD_PISO_NO_ENCONTRADA", StatusCodes.Status404NotFound)]
    [InlineData("PISO_NO_DISPONIBLE", StatusCodes.Status503ServiceUnavailable)]
    public async Task ConsultarSolicitudPiso_Fallo_MapeaCodigoAHttp(string codigo, int esperado)
    {
        var controller = new TrasladoController(SenderQueResponde(Fallo<EstadoSolicitudIngresoPisoDto>(codigo)));

        var respuesta = await controller.ConsultarSolicitudPiso("PH-RC-1", CancellationToken.None);

        Assert.Equal(esperado, CodigoHttp(respuesta));
    }

    [Fact]
    public async Task ConsultarSolicitudPiso_ConExito_Devuelve200()
    {
        var controller = new TrasladoController(SenderQueResponde(ExitoSinValor<EstadoSolicitudIngresoPisoDto>()));

        var respuesta = await controller.ConsultarSolicitudPiso("PH-RC-1", CancellationToken.None);

        Assert.Equal(StatusCodes.Status200OK, CodigoHttp(respuesta));
    }

    [Fact]
    public async Task FalloSinCodigo_UsaErrorGenericoDeTraslado()
    {
        var controller = new TrasladoController(SenderQueResponde(FalloSinDetalle<EnviarSolicitudPisoResponse>()));

        var respuesta = await controller.EnviarSolicitudPiso(Piso, CancellationToken.None);

        Assert.Equal(StatusCodes.Status422UnprocessableEntity, CodigoHttp(respuesta));
        Assert.Equal("ERROR_TRASLADO", ErrorUnico(respuesta).Code);
    }
}
