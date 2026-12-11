using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Domain.Comun;
using Urgencias.Domain.Enums;
using Urgencias.Infrastructure.ModulosExternos.Simulados;
using Xunit;

namespace Urgencias.Tests.Infraestructura;

public sealed class ImagenologiaClienteSimuladoTests
{
    private readonly ImagenologiaClienteSimulado _imagenologia = new();

    private static SolicitudEstudioImagen CrearSolicitud(Guid claveOrigen) =>
        new(claveOrigen, "URG-20261210-60000002", Guid.NewGuid(), TipoEstudioImagen.Radiografia,
            PrioridadEstudioImagen.Normal, Guid.NewGuid(), null);

    [Fact]
    public async Task Crear_MismaClaveOrigen_DevuelveElMismoFolio()
    {
        var clave = Guid.NewGuid();

        var primero = await _imagenologia.CrearSolicitudAsync(CrearSolicitud(clave));
        var reintento = await _imagenologia.CrearSolicitudAsync(CrearSolicitud(clave));

        Assert.Equal(primero.FolioSolicitud, reintento.FolioSolicitud);
        Assert.StartsWith("IMG-SIM-", primero.FolioSolicitud);
        Assert.Equal(CodigosImagenologia.EstadoSolicitada, primero.Estado);
    }

    [Fact]
    public async Task Consultar_FolioSimulado_DevuelveInformada()
    {
        var acuse = await _imagenologia.CrearSolicitudAsync(CrearSolicitud(Guid.NewGuid()));

        var estado = await _imagenologia.ConsultarSolicitudAsync(acuse.FolioSolicitud);

        Assert.NotNull(estado);
        Assert.Equal(CodigosImagenologia.EstadoInformada, estado.Estado);
        var informe = estado.Informe;
        Assert.NotNull(informe);
        Assert.True(informe.Firmado);
        Assert.Equal(EstadoSolicitud.Atendida, estado.AEstadoGenerico(DateTimeOffset.UtcNow).Estado);
    }

    [Fact]
    public async Task Consultar_FolioAjeno_DevuelveNull()
    {
        Assert.Null(await _imagenologia.ConsultarSolicitudAsync("IMG-2026-000001"));
    }

    [Fact]
    public async Task Catalogo_TraeLosSeisCodigosConfirmados()
    {
        var catalogo = await _imagenologia.ObtenerCatalogoAsync();

        Assert.Equal(
            new[] { "RADIOGRAFIA", "RADIOGRAFIA_PORTATIL", "FLUOROSCOPIA", "ULTRASONIDO", "TOMOGRAFIA", "RESONANCIA" },
            catalogo.Select(e => e.Codigo).ToArray());
    }
}
