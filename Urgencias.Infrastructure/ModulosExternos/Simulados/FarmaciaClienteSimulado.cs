using System.Collections.Concurrent;
using Urgencias.Application.ModulosExternos;
using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Domain.Comun;
using Urgencias.Domain.Enums;

namespace Urgencias.Infrastructure.ModulosExternos.Simulados;

/// <summary>
/// SIMULADO. El Cuadro Básico real lo tiene Farmacia; estas claves (SIM-MED-...) y existencias son inventadas
/// y solo sirven para probar mientras no exista su API. Las existencias son fijas (no se descuentan).
/// </summary>
public sealed class FarmaciaClienteSimulado : IFarmaciaCliente
{
    private const string PrefijoFolio = "FAR-SIM-";

    private static readonly IReadOnlyDictionary<string, (string Descripcion, int Existencia)> CuadroBasicoSimulado =
        new Dictionary<string, (string Descripcion, int Existencia)>(StringComparer.OrdinalIgnoreCase)
        {
            ["SIM-MED-001"] = ("Paracetamol 500 mg, tableta", 200),
            ["SIM-MED-002"] = ("Ketorolaco 30 mg/ml, solución inyectable", 20),
            ["SIM-MED-003"] = ("Ceftriaxona 1 g, solución inyectable", 4),
            ["SIM-MED-004"] = ("Omeprazol 40 mg, solución inyectable", 0),
            ["SIM-MED-005"] = ("Cloruro de sodio 0.9 %, solución inyectable 1000 ml", 50),
            ["SIM-MED-006"] = ("Bencilpenicilina procaínica 800 000 UI, suspensión inyectable", 10)
        };

    // Misma ClaveOrigen = mismo folio = misma receta (no se duplica al reintentar).
    private readonly ConcurrentDictionary<string, AcuseRecetaFarmacia> _recetas = new(StringComparer.Ordinal);

    public DepartamentoExterno Departamento => DepartamentoExterno.Farmacia;

    public Task<MedicamentoCuadroBasico?> BuscarEnCuadroBasicoAsync(string clave, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (string.IsNullOrWhiteSpace(clave) || !CuadroBasicoSimulado.TryGetValue(clave.Trim(), out var medicamento))
        {
            return Task.FromResult<MedicamentoCuadroBasico?>(null);
        }

        return Task.FromResult<MedicamentoCuadroBasico?>(
            new MedicamentoCuadroBasico(clave.Trim().ToUpperInvariant(), medicamento.Descripcion));
    }

    public Task<AcuseRecetaFarmacia> EnviarRecetaAsync(SolicitudMedicamento solicitud, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(solicitud);
        cancellationToken.ThrowIfCancellationRequested();

        var folio = FolioDesde(solicitud.ClaveOrigen);
        return Task.FromResult(_recetas.GetOrAdd(folio, _ => Evaluar(folio, solicitud)));
    }

    public Task<AcuseRecetaFarmacia?> ConsultarRecetaAsync(string folioFarmacia, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (string.IsNullOrWhiteSpace(folioFarmacia) || !_recetas.TryGetValue(folioFarmacia.Trim(), out var acuse))
        {
            return Task.FromResult<AcuseRecetaFarmacia?>(null);
        }

        return Task.FromResult<AcuseRecetaFarmacia?>(acuse);
    }

    public async Task<EstadoSolicitudExterna?> ConsultarEstadoAsync(
        string folioExterno,
        CancellationToken cancellationToken = default)
    {
        var acuse = await ConsultarRecetaAsync(folioExterno, cancellationToken);

        return acuse is null
            ? null
            : new EstadoSolicitudExterna(
                acuse.FolioFarmacia,
                CodigosFarmacia.AEstadoGenerico(acuse.Estado),
                acuse.Mensaje,
                DateTimeOffset.UtcNow);
    }

    private static AcuseRecetaFarmacia Evaluar(string folio, SolicitudMedicamento solicitud)
    {
        var desconocidas = solicitud.Partidas
            .Where(p => !CuadroBasicoSimulado.ContainsKey(p.ClaveCuadroBasico))
            .Select(p => p.ClaveCuadroBasico)
            .ToList();

        if (desconocidas.Count > 0)
        {
            return new AcuseRecetaFarmacia(
                folio,
                CodigosFarmacia.EstadoRechazada,
                [],
                $"Claves fuera del Cuadro Básico (simulado): {string.Join(", ", desconocidas)}.");
        }

        var partidas = solicitud.Partidas
            .Select(p => new PartidaSurtidaFarmacia(
                p.ClaveCuadroBasico,
                p.Cantidad,
                Math.Min(p.Cantidad, CuadroBasicoSimulado[p.ClaveCuadroBasico].Existencia)))
            .ToList();

        return partidas.TrueForAll(p => p.Surtida >= p.Solicitada)
            ? new AcuseRecetaFarmacia(folio, CodigosFarmacia.EstadoListaParaRecoger, partidas, null)
            : new AcuseRecetaFarmacia(
                folio,
                CodigosFarmacia.EstadoParcialConVale,
                partidas,
                "Existencia insuficiente: se entrega lo disponible y un vale por lo faltante (simulado).");
    }

    private static string FolioDesde(Guid claveOrigen) =>
        $"{PrefijoFolio}{claveOrigen.ToString("N")[..12].ToUpperInvariant()}";
}
