using System.Net;
using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Domain.Comun;
using Urgencias.Domain.Constantes;
using Urgencias.Domain.Enums;
using Urgencias.Infrastructure.ModulosExternos.Simulados;
using Xunit;

namespace Urgencias.Tests.Infraestructura;

/// <summary>
/// Casos que faltaban de los simuladores de Banco de Sangre y Almacén:
/// unidades adicionales, consultas por folio simulado o ajeno y el estado genérico de CU23.
/// </summary>
public sealed class SimuladoresBancoYAlmacenCasosBordeTests
{
    private readonly BancoDeSangreClienteSimulado _banco = new();
    private readonly AlmacenClienteSimulado _almacen = new();

    private async Task<string> FolioBancoSimuladoAsync()
    {
        var acuse = await _banco.CrearSolicitudAsync(
            new SolicitudSangre(Guid.NewGuid(), Guid.NewGuid(), ComponenteSanguineo.Eritrocitos, 2, PrioridadSangre.Urgente, Guid.NewGuid()));
        return acuse.Folio;
    }

    private async Task<string> FolioAlmacenSimuladoAsync()
    {
        var acuse = await _almacen.CrearSolicitudAsync(
            new SolicitudInsumosAlmacen(Guid.NewGuid(), PrioridadInsumos.Urgente, [new PartidaSolicitudInsumo("INS-GASA-10", 5)]));
        return acuse.Folio;
    }

    // ---------- Banco de Sangre ----------

    [Fact]
    public void Banco_DeclaraSuDepartamento()
    {
        Assert.Equal(DepartamentoExterno.BancoDeSangre, _banco.Departamento);
    }

    [Fact]
    public async Task Banco_Adicionales_ConFolioSimulado_QuedaEnAtencion()
    {
        var folio = await FolioBancoSimuladoAsync();

        var acuse = await _banco.SolicitarAdicionalesAsync(folio, new AdicionalSangre(Guid.NewGuid(), 2));

        Assert.Equal(folio, acuse.Folio);
        Assert.Equal(CodigosBancoSangre.EstadoEnAtencion, acuse.Estado);
    }

    [Fact]
    public async Task Banco_Adicionales_FolioAjeno_Lanza404()
    {
        var ex = await Assert.ThrowsAsync<HttpRequestException>(() =>
            _banco.SolicitarAdicionalesAsync("BS-REAL-0001", new AdicionalSangre(Guid.NewGuid(), 1)));

        Assert.Equal(HttpStatusCode.NotFound, ex.StatusCode);
    }

    [Fact]
    public async Task Banco_Adicionales_MasUnidadesDeLasDisponibles_Lanza422()
    {
        var folio = await FolioBancoSimuladoAsync();

        var ex = await Assert.ThrowsAsync<HttpRequestException>(() =>
            _banco.SolicitarAdicionalesAsync(folio, new AdicionalSangre(Guid.NewGuid(), 5)));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, ex.StatusCode);
    }

    [Fact]
    public async Task Banco_ConsultarSolicitud_FolioSimulado_EntregadaSinUnidades()
    {
        var folio = await FolioBancoSimuladoAsync();

        var estado = await _banco.ConsultarSolicitudAsync(folio);

        Assert.NotNull(estado);
        Assert.Equal(CodigosBancoSangre.EstadoEntregada, estado.Estado);
        Assert.Null(estado.Entregadas);
    }

    [Fact]
    public async Task Banco_ConsultarEstado_FolioSimuladoAtendidaYFolioAjenoNull()
    {
        var folio = await FolioBancoSimuladoAsync();

        var estado = await _banco.ConsultarEstadoAsync(folio);

        Assert.NotNull(estado);
        Assert.Equal(EstadoSolicitud.Atendida, estado.Estado);
        Assert.Null(await _banco.ConsultarEstadoAsync("BS-REAL-0001"));
        Assert.Null(await _banco.ConsultarEstadoAsync("   "));
    }

    // ---------- Almacén ----------

    [Fact]
    public void Almacen_DeclaraSuDepartamento()
    {
        Assert.Equal(DepartamentoExterno.Almacen, _almacen.Departamento);
    }

    [Fact]
    public async Task Almacen_Recepcion_FolioAjeno_Lanza404()
    {
        var ex = await Assert.ThrowsAsync<HttpRequestException>(() =>
            _almacen.ConfirmarRecepcionAsync("ALM-0001", Acuse("SAL-0001")));

        Assert.Equal(HttpStatusCode.NotFound, ex.StatusCode);
    }

    [Fact]
    public async Task Almacen_Recepcion_SalidaQueNoEsDeEseFolio_Lanza404()
    {
        var folio = await FolioAlmacenSimuladoAsync();

        var ex = await Assert.ThrowsAsync<HttpRequestException>(() =>
            _almacen.ConfirmarRecepcionAsync(folio, Acuse("SAL-SIM-OTRA")));

        Assert.Equal(HttpStatusCode.NotFound, ex.StatusCode);
    }

    [Fact]
    public async Task Almacen_ConsultarEstado_FolioSimuladoAtendidaYFolioAjenoNull()
    {
        var folio = await FolioAlmacenSimuladoAsync();

        var estado = await _almacen.ConsultarEstadoAsync(folio);

        Assert.NotNull(estado);
        Assert.Equal(EstadoSolicitud.Atendida, estado.Estado);
        Assert.Null(await _almacen.ConsultarEstadoAsync("ALM-0001"));
        Assert.Null(await _almacen.ConsultarEstadoAsync(""));
    }

    private static AcuseRecepcionInsumos Acuse(string folioSalida) =>
        new(folioSalida, "enf-01", RolesUrgencias.Enfermeria, null, [new PartidaAceptadaInsumo("INS-GASA-10", 5)], null);
}
