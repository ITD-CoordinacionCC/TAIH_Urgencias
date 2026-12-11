using Microsoft.AspNetCore.Http;
using Urgencias.Application.CasosUso.Insumos.ActualizarSeguimientoInsumos;
using Urgencias.Application.CasosUso.Insumos.ConfirmarRecepcionInsumos;
using Urgencias.Application.CasosUso.Insumos.SolicitarInsumos;
using Urgencias.Application.Comun;
using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Domain.Enums;
using Urgencias.Web.Controllers;
using Xunit;
using static Urgencias.Tests.Controladores.ControladorPruebas;

namespace Urgencias.Tests.Controladores;

public sealed class InsumosControllerTests
{
    private const string FolioAlmacen = "ALM-20261211-0001";
    private const string FolioSalida = "SAL-20261211-0001";

    private static readonly SolicitarInsumosCommand Solicitud =
        new(PrioridadInsumos.Urgente, [new PartidaSolicitudInsumo("GASA-01", 5)], Folio);

    private static readonly ConfirmarRecepcionInsumosCommand Recepcion =
        new(FolioAlmacen, FolioSalida, [new PartidaAceptadaInsumo("GASA-01", 5)]);

    private static Resultado<RequisicionInsumosResponse> Requisicion(bool pendienteEnvio) =>
        Resultado<RequisicionInsumosResponse>.Ok(new RequisicionInsumosResponse(
            Guid.NewGuid(), FolioAlmacen, Folio, "URGENTE", "SOLICITADA", pendienteEnvio, [], [], []));

    private static Resultado<RecepcionInsumosResponse> RecepcionRegistrada(bool acusePendiente) =>
        Resultado<RecepcionInsumosResponse>.Ok(new RecepcionInsumosResponse(FolioAlmacen, FolioSalida, "RECIBIDA", acusePendiente));

    [Fact]
    public async Task ConsultarCatalogo_ConExito_Devuelve200()
    {
        IReadOnlyList<InsumoCatalogoDto> catalogo = [new("GASA-01", "Gasa estéril 10x10", "PAQUETE")];
        var controller = new InsumosController(SenderQueResponde(Resultado<IReadOnlyList<InsumoCatalogoDto>>.Ok(catalogo)));

        var respuesta = await controller.ConsultarCatalogo(CancellationToken.None);

        Assert.Equal(StatusCodes.Status200OK, CodigoHttp(respuesta));
    }

    [Fact]
    public async Task ConsultarCatalogo_AlmacenCaido_Devuelve503()
    {
        var controller = new InsumosController(SenderQueResponde(Fallo<IReadOnlyList<InsumoCatalogoDto>>("ALMACEN_NO_DISPONIBLE")));

        var respuesta = await controller.ConsultarCatalogo(CancellationToken.None);

        Assert.Equal(StatusCodes.Status503ServiceUnavailable, CodigoHttp(respuesta));
    }

    [Fact]
    public async Task Solicitar_EnviadaAAlmacen_Devuelve201()
    {
        var controller = new InsumosController(SenderQueResponde(Requisicion(pendienteEnvio: false)));

        var respuesta = await controller.Solicitar(Solicitud, CancellationToken.None);

        Assert.Equal(StatusCodes.Status201Created, CodigoHttp(respuesta));
    }

    [Fact]
    public async Task Solicitar_PendienteDeEnvio_Devuelve202()
    {
        var controller = new InsumosController(SenderQueResponde(Requisicion(pendienteEnvio: true)));

        var respuesta = await controller.Solicitar(Solicitud, CancellationToken.None);

        Assert.Equal(StatusCodes.Status202Accepted, CodigoHttp(respuesta));
    }

    [Fact]
    public async Task Solicitar_IngresoNoActivo_Devuelve409()
    {
        var controller = new InsumosController(SenderQueResponde(Fallo<RequisicionInsumosResponse>("INGRESO_NO_ACTIVO")));

        var respuesta = await controller.Solicitar(Solicitud, CancellationToken.None);

        Assert.Equal(StatusCodes.Status409Conflict, CodigoHttp(respuesta));
    }

    [Fact]
    public async Task ActualizarSeguimiento_ConExito_Devuelve200()
    {
        var controller = new InsumosController(SenderQueResponde(Requisicion(pendienteEnvio: false)));

        var respuesta = await controller.ActualizarSeguimiento(
            new ActualizarSeguimientoInsumosCommand(FolioAlmacen), CancellationToken.None);

        Assert.Equal(StatusCodes.Status200OK, CodigoHttp(respuesta));
    }

    [Fact]
    public async Task ActualizarSeguimiento_RequisicionInexistente_Devuelve404()
    {
        var controller = new InsumosController(SenderQueResponde(Fallo<RequisicionInsumosResponse>("REQUISICION_NO_ENCONTRADA")));

        var respuesta = await controller.ActualizarSeguimiento(
            new ActualizarSeguimientoInsumosCommand(FolioAlmacen), CancellationToken.None);

        Assert.Equal(StatusCodes.Status404NotFound, CodigoHttp(respuesta));
    }

    [Fact]
    public async Task ConfirmarRecepcion_AcuseEnviado_Devuelve201()
    {
        var controller = new InsumosController(SenderQueResponde(RecepcionRegistrada(acusePendiente: false)));

        var respuesta = await controller.ConfirmarRecepcion(Recepcion, CancellationToken.None);

        Assert.Equal(StatusCodes.Status201Created, CodigoHttp(respuesta));
    }

    [Fact]
    public async Task ConfirmarRecepcion_AcusePendiente_Devuelve202()
    {
        var controller = new InsumosController(SenderQueResponde(RecepcionRegistrada(acusePendiente: true)));

        var respuesta = await controller.ConfirmarRecepcion(Recepcion, CancellationToken.None);

        Assert.Equal(StatusCodes.Status202Accepted, CodigoHttp(respuesta));
    }

    [Theory]
    [InlineData("FOLIO_NO_ENCONTRADO", StatusCodes.Status404NotFound)]
    [InlineData("REQUISICION_NO_ENCONTRADA", StatusCodes.Status404NotFound)]
    [InlineData("COMPROBANTE_NO_ENCONTRADO", StatusCodes.Status404NotFound)]
    [InlineData("INGRESO_NO_ACTIVO", StatusCodes.Status409Conflict)]
    [InlineData("RECEPCION_YA_REGISTRADA", StatusCodes.Status409Conflict)]
    [InlineData("ALMACEN_NO_DISPONIBLE", StatusCodes.Status503ServiceUnavailable)]
    [InlineData("CANTIDAD_EXCEDE_SURTIDO", StatusCodes.Status422UnprocessableEntity)]
    public async Task ConfirmarRecepcion_ConFallo_MapeaCodigoDeNegocioAHttp(string codigo, int esperado)
    {
        var controller = new InsumosController(SenderQueResponde(Fallo<RecepcionInsumosResponse>(codigo)));

        var respuesta = await controller.ConfirmarRecepcion(Recepcion, CancellationToken.None);

        Assert.Equal(esperado, CodigoHttp(respuesta));
        var error = ErrorUnico(respuesta);
        Assert.Equal(codigo, error.Code);
        Assert.Equal(Detalle, error.Detail);
    }

    [Fact]
    public async Task ConfirmarRecepcion_FalloSinCodigo_UsaErrorGenerico()
    {
        var controller = new InsumosController(SenderQueResponde(FalloSinDetalle<RecepcionInsumosResponse>()));

        var respuesta = await controller.ConfirmarRecepcion(Recepcion, CancellationToken.None);

        Assert.Equal(StatusCodes.Status422UnprocessableEntity, CodigoHttp(respuesta));
        Assert.Equal("ERROR_ALMACEN", ErrorUnico(respuesta).Code);
    }
}
