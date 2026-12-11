using Microsoft.AspNetCore.Http;
using NSubstitute;
using Urgencias.Application.CasosUso.Imagenologia.ConsultarEstudioImagen;
using Urgencias.Application.CasosUso.Imagenologia.SolicitarEstudioImagen;
using Urgencias.Application.Comun;
using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Domain.Enums;
using Urgencias.Web.Controllers;
using Xunit;
using static Urgencias.Tests.Controladores.ControladorPruebas;

namespace Urgencias.Tests.Controladores;

public sealed class ImagenologiaControllerTests
{
    private const string FolioImagen = "IMG-20261211-0001";

    private static readonly SolicitarEstudioImagenCommand Solicitud = new(Folio, TipoEstudioImagen.Radiografia);

    private static Resultado<SolicitarEstudioImagenResponse> EstudioSolicitado(bool pendiente) =>
        Resultado<SolicitarEstudioImagenResponse>.Ok(new SolicitarEstudioImagenResponse(
            Folio, Guid.NewGuid(), FolioImagen, "RADIOGRAFIA", "URGENTE", "SOLICITADA", pendiente));

    [Fact]
    public async Task Solicitar_EnviadaAImagenologia_Devuelve201()
    {
        var controller = new ImagenologiaController(SenderQueResponde(EstudioSolicitado(pendiente: false)));

        var respuesta = await controller.Solicitar(Solicitud, CancellationToken.None);

        Assert.Equal(StatusCodes.Status201Created, CodigoHttp(respuesta));
    }

    [Fact]
    public async Task Solicitar_PendienteDeEnvio_Devuelve202()
    {
        var controller = new ImagenologiaController(SenderQueResponde(EstudioSolicitado(pendiente: true)));

        var respuesta = await controller.Solicitar(Solicitud, CancellationToken.None);

        Assert.Equal(StatusCodes.Status202Accepted, CodigoHttp(respuesta));
    }

    [Theory]
    [InlineData("FOLIO_NO_ENCONTRADO", StatusCodes.Status404NotFound)]
    [InlineData("ESTUDIO_NO_ENCONTRADO", StatusCodes.Status404NotFound)]
    [InlineData("INGRESO_NO_ACTIVO", StatusCodes.Status409Conflict)]
    [InlineData("IMAGENOLOGIA_NO_DISPONIBLE", StatusCodes.Status503ServiceUnavailable)]
    [InlineData("IMAGENOLOGIA_RECHAZO_SOLICITUD", StatusCodes.Status422UnprocessableEntity)]
    public async Task Solicitar_ConFallo_MapeaCodigoDeNegocioAHttp(string codigo, int esperado)
    {
        var controller = new ImagenologiaController(SenderQueResponde(Fallo<SolicitarEstudioImagenResponse>(codigo)));

        var respuesta = await controller.Solicitar(Solicitud, CancellationToken.None);

        Assert.Equal(esperado, CodigoHttp(respuesta));
        var error = ErrorUnico(respuesta);
        Assert.Equal(codigo, error.Code);
        Assert.Equal(Detalle, error.Detail);
    }

    [Fact]
    public async Task Solicitar_FalloSinCodigo_UsaErrorGenerico()
    {
        var controller = new ImagenologiaController(SenderQueResponde(FalloSinDetalle<SolicitarEstudioImagenResponse>()));

        var respuesta = await controller.Solicitar(Solicitud, CancellationToken.None);

        Assert.Equal(StatusCodes.Status422UnprocessableEntity, CodigoHttp(respuesta));
        Assert.Equal("ERROR_IMAGENOLOGIA", ErrorUnico(respuesta).Code);
    }

    [Fact]
    public async Task Consultar_EnviaElFolioDeImagenologiaYDevuelve200()
    {
        var sender = SenderQueResponde(ExitoSinValor<EstadoEstudioImagenDto>());
        var controller = new ImagenologiaController(sender);

        var respuesta = await controller.Consultar(FolioImagen, CancellationToken.None);

        Assert.Equal(StatusCodes.Status200OK, CodigoHttp(respuesta));
        await sender.Received(1).Send(
            Arg.Is<ConsultarEstudioImagenQuery>(q => q.FolioSolicitud == FolioImagen),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Consultar_EstudioInexistente_Devuelve404()
    {
        var controller = new ImagenologiaController(SenderQueResponde(Fallo<EstadoEstudioImagenDto>("ESTUDIO_NO_ENCONTRADO")));

        var respuesta = await controller.Consultar(FolioImagen, CancellationToken.None);

        Assert.Equal(StatusCodes.Status404NotFound, CodigoHttp(respuesta));
    }

    [Fact]
    public async Task ConsultarCatalogo_ConExito_Devuelve200()
    {
        var controller = new ImagenologiaController(SenderQueResponde(ExitoSinValor<IReadOnlyList<EstudioCatalogoDto>>()));

        var respuesta = await controller.ConsultarCatalogo(CancellationToken.None);

        Assert.Equal(StatusCodes.Status200OK, CodigoHttp(respuesta));
    }

    [Fact]
    public async Task ConsultarCatalogo_ImagenologiaCaida_Devuelve503()
    {
        var controller = new ImagenologiaController(SenderQueResponde(Fallo<IReadOnlyList<EstudioCatalogoDto>>("IMAGENOLOGIA_NO_DISPONIBLE")));

        var respuesta = await controller.ConsultarCatalogo(CancellationToken.None);

        Assert.Equal(StatusCodes.Status503ServiceUnavailable, CodigoHttp(respuesta));
    }
}
