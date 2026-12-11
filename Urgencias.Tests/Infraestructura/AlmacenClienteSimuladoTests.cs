using System.Net;
using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Domain.Comun;
using Urgencias.Domain.Constantes;
using Urgencias.Domain.Enums;
using Urgencias.Infrastructure.ModulosExternos.Simulados;
using Xunit;

namespace Urgencias.Tests.Infraestructura;

public sealed class AlmacenClienteSimuladoTests
{
    private readonly AlmacenClienteSimulado _almacen = new();

    private static SolicitudInsumosAlmacen CrearSolicitud(Guid borradorId, string clave = "INS-GASA-10") =>
        new(borradorId, PrioridadInsumos.Normal, [new PartidaSolicitudInsumo(clave, 5)]);

    [Fact]
    public async Task Crear_MismoBorrador_DevuelveElMismoFolio()
    {
        var borrador = Guid.NewGuid();

        var primero = await _almacen.CrearSolicitudAsync(CrearSolicitud(borrador));
        var reintento = await _almacen.CrearSolicitudAsync(CrearSolicitud(borrador));

        Assert.Equal(primero.Folio, reintento.Folio);
        Assert.StartsWith("ALM-SIM-", primero.Folio);
        Assert.Equal(CodigosAlmacen.EstadoSolicitada, primero.Estado);
    }

    [Fact]
    public async Task Crear_ClaveFueraDelCatalogo_Lanza422()
    {
        var ex = await Assert.ThrowsAsync<HttpRequestException>(() =>
            _almacen.CrearSolicitudAsync(CrearSolicitud(Guid.NewGuid(), "INS-NO-EXISTE")));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, ex.StatusCode);
    }

    [Fact]
    public async Task Seguimiento_YRecepcion_ConElFolioDeSalidaSimulado()
    {
        var acuse = await _almacen.CrearSolicitudAsync(CrearSolicitud(Guid.NewGuid()));

        var seguimiento = await _almacen.ConsultarSeguimientoAsync(acuse.Folio);

        Assert.NotNull(seguimiento);
        Assert.Equal(CodigosAlmacen.EstadoSurtida, seguimiento.Estado);
        var folioSalida = Assert.Single(seguimiento.Comprobantes);
        Assert.StartsWith("SAL-SIM-", folioSalida);

        var estado = await _almacen.ConfirmarRecepcionAsync(
            acuse.Folio,
            new AcuseRecepcionInsumos(folioSalida, "enf-01", RolesUrgencias.Enfermeria, null, [new PartidaAceptadaInsumo("INS-GASA-10", 5)], null));

        Assert.Equal(CodigosAlmacen.EstadoRecibida, estado);
    }

    [Fact]
    public async Task Seguimiento_FolioAjeno_DevuelveNull()
    {
        Assert.Null(await _almacen.ConsultarSeguimientoAsync("ALM-0001"));
    }

    [Fact]
    public async Task Catalogo_TraeLasClavesDeEjemplo()
    {
        var catalogo = await _almacen.ObtenerCatalogoAsync();

        Assert.Contains(catalogo, i => i.Clave == "INS-GASA-10");
        Assert.Contains(catalogo, i => i.Clave == "INS-CAT-18G");
        Assert.All(catalogo, i => Assert.False(string.IsNullOrWhiteSpace(i.Unidad)));
    }
}
