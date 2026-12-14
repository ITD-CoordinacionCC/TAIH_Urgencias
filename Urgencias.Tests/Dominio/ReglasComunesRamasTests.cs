using System.Net;
using Urgencias.Application.ModulosExternos;
using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Domain.Comun;
using Urgencias.Domain.Entidades;
using Urgencias.Domain.Enums;
using Xunit;

namespace Urgencias.Tests.Dominio;

/// <summary>
/// Reglas compartidas por los casos de B: cuándo un error de otro módulo es rechazo de datos o falla
/// transitoria, estados de Farmacia, formato de códigos CIE-10 y estado genérico de un estudio de imagen.
/// </summary>
public sealed class ReglasComunesRamasTests
{
    // ---------- FallosModuloExterno ----------

    [Theory]
    [InlineData(HttpStatusCode.BadRequest, true)]
    [InlineData(HttpStatusCode.NotFound, true)]
    [InlineData(HttpStatusCode.Conflict, true)]
    [InlineData(HttpStatusCode.UnprocessableEntity, true)]
    [InlineData(HttpStatusCode.Unauthorized, false)]
    [InlineData(HttpStatusCode.RequestTimeout, false)]
    [InlineData(HttpStatusCode.TooManyRequests, false)]
    [InlineData(HttpStatusCode.InternalServerError, false)]
    [InlineData(HttpStatusCode.ServiceUnavailable, false)]
    public void EsRechazoDeDatos_SoloErrores4xxDeContenido(HttpStatusCode status, bool esperado)
    {
        Assert.Equal(esperado, FallosModuloExterno.EsRechazoDeDatos(new HttpRequestException("error", null, status)));
    }

    [Fact]
    public void EsRechazoDeDatos_SinCodigoOConOtraExcepcion_NoEsRechazo()
    {
        Assert.False(FallosModuloExterno.EsRechazoDeDatos(new HttpRequestException("sin conexión")));
        Assert.False(FallosModuloExterno.EsRechazoDeDatos(new InvalidOperationException("otro error")));
    }

    [Fact]
    public void EsFalloTransitorio_RedTimeoutY5xxSiRechazosYOtrosErroresNo()
    {
        var ninguno = CancellationToken.None;

        Assert.True(FallosModuloExterno.EsFalloTransitorio(new HttpRequestException("sin conexión"), ninguno));
        Assert.True(FallosModuloExterno.EsFalloTransitorio(new HttpRequestException("caído", null, HttpStatusCode.ServiceUnavailable), ninguno));
        Assert.True(FallosModuloExterno.EsFalloTransitorio(new TimeoutException("sin respuesta"), ninguno));
        Assert.True(FallosModuloExterno.EsFalloTransitorio(new TaskCanceledException("timeout"), ninguno));
        Assert.False(FallosModuloExterno.EsFalloTransitorio(new HttpRequestException("datos inválidos", null, HttpStatusCode.UnprocessableEntity), ninguno));
        Assert.False(FallosModuloExterno.EsFalloTransitorio(new InvalidOperationException("error de programación"), ninguno));
    }

    [Fact]
    public void EsFalloTransitorio_SiElUsuarioCancelo_NoEsTransitorio()
    {
        using var cancelacion = new CancellationTokenSource();
        cancelacion.Cancel();

        Assert.False(FallosModuloExterno.EsFalloTransitorio(new TaskCanceledException("cancelado"), cancelacion.Token));
    }

    // ---------- CodigosFarmacia ----------

    [Theory]
    [InlineData("ENTREGADA", EstadoSolicitud.Atendida)]
    [InlineData("lista_para_recoger", EstadoSolicitud.Pendiente)]
    [InlineData("RECHAZADA", EstadoSolicitud.Rechazada)]
    [InlineData("cancelada", EstadoSolicitud.Rechazada)]
    [InlineData("VENCIDA", EstadoSolicitud.Rechazada)]
    [InlineData("RECIBIDA", EstadoSolicitud.Pendiente)]
    [InlineData("en_validacion", EstadoSolicitud.Pendiente)]
    [InlineData("PENDIENTE_ENVIO", EstadoSolicitud.Pendiente)]
    [InlineData("", EstadoSolicitud.Pendiente)]
    [InlineData(null, EstadoSolicitud.Pendiente)]
    [InlineData("PARCIAL_CON_VALE", EstadoSolicitud.Pendiente)]
    [InlineData("OTRO_ESTADO", EstadoSolicitud.Aceptada)]
    public void Farmacia_AEstadoGenerico(string? estado, EstadoSolicitud esperado)
    {
        Assert.Equal(esperado, CodigosFarmacia.AEstadoGenerico(estado));
    }

    // ---------- DiagnosticoCie10 ----------

    [Theory]
    [InlineData(null, false)]
    [InlineData("   ", false)]
    [InlineData("I21.9", true)]
    [InlineData("k37", true)]
    public void Cie10_TieneFormatoCodigo(string? codigo, bool esperado)
    {
        Assert.Equal(esperado, DiagnosticoCie10.TieneFormatoCodigo(codigo));
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("  ", false)]
    [InlineData("J45", true)]
    [InlineData("infarto", false)]
    public void Cie10_PareceCodigo(string? texto, bool esperado)
    {
        Assert.Equal(esperado, DiagnosticoCie10.PareceCodigo(texto));
    }

    // ---------- Estado genérico de un estudio (CU23) ----------

    [Fact]
    public void EstudioImagen_AEstadoGenerico_UsaLaImpresionSoloSiHayInforme()
    {
        var ahora = DateTimeOffset.UtcNow;
        var informado = new EstadoEstudioImagenDto(
            "IMG-1", "RADIOGRAFIA", CodigosImagenologia.EstadoInformada, null, null, null,
            new InformeRadiologicoDto("Hallazgos", "Sin fracturas", null, null, true));
        var programado = new EstadoEstudioImagenDto(
            "IMG-2", "RADIOGRAFIA", CodigosImagenologia.EstadoProgramada, null, null, null, null);

        var generico1 = informado.AEstadoGenerico(ahora);
        var generico2 = programado.AEstadoGenerico(ahora);

        Assert.Equal(EstadoSolicitud.Atendida, generico1.Estado);
        Assert.Equal("Sin fracturas", generico1.Resultado);
        Assert.Equal(EstadoSolicitud.Aceptada, generico2.Estado);
        Assert.Null(generico2.Resultado);
    }
}
