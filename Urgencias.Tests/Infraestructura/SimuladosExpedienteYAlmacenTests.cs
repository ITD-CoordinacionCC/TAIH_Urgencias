using System.Net;
using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Infrastructure.ModulosExternos.Simulados;
using Xunit;

namespace Urgencias.Tests.Infraestructura;

/// <summary>Simuladores de Persona C: reportes a Expediente (CU29) y alertas de insumos de Almacén.</summary>
public sealed class SimuladosExpedienteYAlmacenTests
{
    private static readonly CancellationToken Cancelado = new(canceled: true);

    private static DocumentoClinicoExpediente Documento(string folio) =>
        new(folio, Guid.NewGuid(), "NOTA_MEDICA", "NOTA_EGRESO", Guid.NewGuid(), DateTimeOffset.UtcNow, new { texto = "Alta" });

    private static FallecimientoExpediente Fallecimiento(string causa) =>
        new("URG-1-DEF", Guid.NewGuid(), DateTimeOffset.UtcNow, causa, "Paro cardiaco", Guid.NewGuid(), null);

    // ---- Expediente ----

    [Fact]
    public async Task Expediente_Documento_DevuelveFolioEstableYFirmado()
    {
        var cliente = new ExpedienteReportesClienteSimulado();

        var a = await cliente.EnviarDocumentoClinicoAsync(Documento("URG-1-REP"));
        var b = await cliente.EnviarDocumentoClinicoAsync(Documento("URG-1-REP"));

        Assert.Equal("FIRMADO", a.Estado);
        Assert.StartsWith(ExpedienteReportesClienteSimulado.PrefijoFolio, a.FolioDocumento);
        Assert.Equal(a.FolioDocumento, b.FolioDocumento);
        Assert.NotEqual(a.FolioDocumento, ExpedienteReportesClienteSimulado.Folio("URG-2-REP"));
        Assert.True(a.FolioDocumento!.Length <= 30);
    }

    [Fact]
    public async Task Expediente_Documento_NuloOCancelado_Falla()
    {
        var cliente = new ExpedienteReportesClienteSimulado();

        await Assert.ThrowsAsync<ArgumentNullException>(() => cliente.EnviarDocumentoClinicoAsync(null!));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cliente.EnviarDocumentoClinicoAsync(Documento("URG-1"), Cancelado));
    }

    [Fact]
    public async Task Expediente_Fallecimiento_ConCausa_SeRegistra()
    {
        var acuse = await new ExpedienteReportesClienteSimulado().RegistrarFallecimientoAsync(Fallecimiento("I46.9"));

        Assert.Equal("URG-1-DEF", acuse.FolioReferencia);
        Assert.Equal("FIRMADO", acuse.Estado);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Expediente_Fallecimiento_SinCausa_Responde400(string causa)
    {
        var error = await Assert.ThrowsAsync<HttpRequestException>(() =>
            new ExpedienteReportesClienteSimulado().RegistrarFallecimientoAsync(Fallecimiento(causa)));

        Assert.Equal(HttpStatusCode.BadRequest, error.StatusCode);
    }

    [Fact]
    public async Task Expediente_Fallecimiento_NuloOCancelado_Falla()
    {
        var cliente = new ExpedienteReportesClienteSimulado();

        await Assert.ThrowsAsync<ArgumentNullException>(() => cliente.RegistrarFallecimientoAsync(null!));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cliente.RegistrarFallecimientoAsync(Fallecimiento("I46.9"), Cancelado));
    }

    // ---- Alertas de Almacén ----

    [Fact]
    public async Task Almacen_ListaLasAlertasDePrueba()
    {
        var alertas = await new AlmacenAlertasClienteSimulado().ListarAlertasPendientesAsync();

        Assert.Equal(2, alertas.Count);
        Assert.Contains(alertas, a => a.AlertaId == "ALR-SIM-0001");
    }

    [Fact]
    public async Task Almacen_AcusarAlertaExistente_Funciona()
    {
        var acuse = new AlmacenAlertasClienteSimulado().AcusarAlertaAsync("ALR-SIM-0002", Guid.NewGuid(), null);

        await acuse;
        Assert.True(acuse.IsCompletedSuccessfully);
    }

    [Fact]
    public async Task Almacen_AcusarAlertaInexistente_Responde404()
    {
        var error = await Assert.ThrowsAsync<HttpRequestException>(() =>
            new AlmacenAlertasClienteSimulado().AcusarAlertaAsync("ALR-NO-EXISTE", Guid.NewGuid(), "token"));

        Assert.Equal(HttpStatusCode.NotFound, error.StatusCode);
    }

    [Fact]
    public async Task Almacen_Cancelado_Falla()
    {
        var cliente = new AlmacenAlertasClienteSimulado();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cliente.ListarAlertasPendientesAsync(Cancelado));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cliente.AcusarAlertaAsync("ALR-SIM-0001", Guid.NewGuid(), null, Cancelado));
    }
}
