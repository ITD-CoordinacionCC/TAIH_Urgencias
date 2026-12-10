using System.Net;
using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Domain.Comun;
using Urgencias.Domain.Enums;
using Urgencias.Infrastructure.ModulosExternos.Simulados;
using Xunit;

namespace Urgencias.Tests.Infraestructura;

public sealed class BancoDeSangreClienteSimuladoTests
{
    private readonly BancoDeSangreClienteSimulado _banco = new();

    private static SolicitudSangre CrearSolicitud(Guid uid, int cantidad = 2) =>
        new(uid, Guid.NewGuid(), ComponenteSanguineo.Eritrocitos, cantidad, PrioridadSangre.Urgente, Guid.NewGuid());

    [Fact]
    public async Task CrearSolicitud_MismoUid_DevuelveElMismoFolio()
    {
        var uid = Guid.NewGuid();

        var primero = await _banco.CrearSolicitudAsync(CrearSolicitud(uid));
        var reintento = await _banco.CrearSolicitudAsync(CrearSolicitud(uid));

        Assert.Equal(primero.Folio, reintento.Folio);
        Assert.StartsWith("BS-SIM-", primero.Folio);
        Assert.Equal(CodigosBancoSangre.EstadoRecibida, primero.Estado);
    }

    [Fact]
    public async Task CrearSolicitud_MasUnidadesDeLasDisponibles_Lanza422()
    {
        var ex = await Assert.ThrowsAsync<HttpRequestException>(() =>
            _banco.CrearSolicitudAsync(CrearSolicitud(Guid.NewGuid(), cantidad: 5)));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, ex.StatusCode);
    }

    [Fact]
    public async Task ConsultarSolicitud_FolioAjeno_DevuelveNull()
    {
        Assert.Null(await _banco.ConsultarSolicitudAsync("BS-REAL-0001"));
    }

    [Fact]
    public async Task ConsultarDisponibilidad_Crioprecipitado_NoHay()
    {
        Assert.False(await _banco.ConsultarDisponibilidadAsync(ComponenteSanguineo.Crioprecipitado, GrupoSanguineo.O, FactorRh.Positivo));
        Assert.True(await _banco.ConsultarDisponibilidadAsync(ComponenteSanguineo.Eritrocitos, null, null));
    }
}
