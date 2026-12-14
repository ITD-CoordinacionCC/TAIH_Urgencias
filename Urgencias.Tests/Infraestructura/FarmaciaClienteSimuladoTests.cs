using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Domain.Comun;
using Urgencias.Domain.Enums;
using Urgencias.Infrastructure.ModulosExternos.Simulados;
using Xunit;

namespace Urgencias.Tests.Infraestructura;

/// <summary>Pruebas del cliente simulado de Farmacia (CU19 y CU23).</summary>
public sealed class FarmaciaClienteSimuladoTests
{
    private readonly FarmaciaClienteSimulado _farmacia = new();

    private static SolicitudMedicamento Receta(Guid claveOrigen, params (string Clave, int Cantidad)[] partidas) =>
        new(claveOrigen,
            "URG-20261211-80000004",
            Guid.NewGuid(),
            null,
            partidas.Select(p => new PartidaSolicitudMedicamento(p.Clave, "1 dosis", ViaAdministracion.Oral, "cada 8 horas", p.Cantidad)).ToList(),
            null);

    [Fact]
    public async Task EnviarReceta_ConExistencia_ListaParaRecoger()
    {
        var acuse = await _farmacia.EnviarRecetaAsync(Receta(Guid.NewGuid(), ("SIM-MED-001", 10)));

        Assert.Equal(CodigosFarmacia.EstadoListaParaRecoger, acuse.Estado);
        Assert.StartsWith("FAR-SIM-", acuse.FolioFarmacia);
        Assert.Equal(10, Assert.Single(acuse.Partidas).Surtida);
    }

    [Fact]
    public async Task EnviarReceta_SinExistenciaCompleta_ParcialConVale()
    {
        // SIM-MED-003 tiene 4 en existencia.
        var acuse = await _farmacia.EnviarRecetaAsync(Receta(Guid.NewGuid(), ("SIM-MED-001", 2), ("SIM-MED-003", 10)));

        Assert.Equal(CodigosFarmacia.EstadoParcialConVale, acuse.Estado);
        Assert.Equal(4, acuse.Partidas.Single(p => p.ClaveCuadroBasico == "SIM-MED-003").Surtida);
        Assert.NotNull(acuse.Mensaje);

        var consultada = await _farmacia.ConsultarRecetaAsync(acuse.FolioFarmacia);
        Assert.NotNull(consultada);
        Assert.Equal(CodigosFarmacia.EstadoParcialConVale, consultada.Estado);
    }

    [Fact]
    public async Task EnviarReceta_ClaveDesconocida_Rechazada()
    {
        var acuse = await _farmacia.EnviarRecetaAsync(Receta(Guid.NewGuid(), ("NO-EXISTE", 1)));

        Assert.Equal(CodigosFarmacia.EstadoRechazada, acuse.Estado);
        Assert.Empty(acuse.Partidas);
    }

    [Fact]
    public async Task EnviarReceta_MismaClaveOrigen_NoDuplicaYSePuedeConsultarSinEstado()
    {
        var claveOrigen = Guid.NewGuid();

        var primero = await _farmacia.EnviarRecetaAsync(Receta(claveOrigen, ("SIM-MED-002", 1)));
        var segundo = await _farmacia.EnviarRecetaAsync(Receta(claveOrigen, ("SIM-MED-002", 1)));
        Assert.Equal(primero.FolioFarmacia, segundo.FolioFarmacia);

        // Otra instancia (otra réplica de la API) reconoce el mismo folio.
        var otraReplica = new FarmaciaClienteSimulado();
        var consultada = await otraReplica.ConsultarRecetaAsync(primero.FolioFarmacia);
        Assert.NotNull(consultada);
        Assert.Equal(primero.Estado, consultada.Estado);
        Assert.Null(await otraReplica.ConsultarRecetaAsync("OTRO-123"));

        var estado = await otraReplica.ConsultarEstadoAsync(primero.FolioFarmacia);
        Assert.NotNull(estado);
        Assert.Equal(EstadoSolicitud.Pendiente, estado.Estado);
    }

    [Fact]
    public async Task BuscarEnCuadroBasico_ClaveConocidaYDesconocida()
    {
        var medicamento = await _farmacia.BuscarEnCuadroBasicoAsync("sim-med-001");

        Assert.NotNull(medicamento);
        Assert.Equal("SIM-MED-001", medicamento.Clave);
        Assert.Null(await _farmacia.BuscarEnCuadroBasicoAsync("NO-EXISTE"));
    }
}
