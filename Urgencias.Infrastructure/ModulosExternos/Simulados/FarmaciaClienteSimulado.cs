using Urgencias.Application.ModulosExternos;
using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Domain.Enums;

namespace Urgencias.Infrastructure.ModulosExternos.Simulados;

/// <summary>
/// SIMULADO. El Cuadro Básico real lo tiene Farmacia; estas claves (SIM-MED-...) son inventadas
/// y solo sirven para probar mientras no exista su API.
/// </summary>
public sealed class FarmaciaClienteSimulado : ModuloExternoSimuladoBase<SolicitudMedicamento>, IFarmaciaCliente
{
    private static readonly IReadOnlyDictionary<string, string> CuadroBasicoSimulado =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["SIM-MED-001"] = "Paracetamol 500 mg, tableta",
            ["SIM-MED-002"] = "Ketorolaco 30 mg/ml, solución inyectable",
            ["SIM-MED-003"] = "Ceftriaxona 1 g, solución inyectable",
            ["SIM-MED-004"] = "Omeprazol 40 mg, solución inyectable",
            ["SIM-MED-005"] = "Cloruro de sodio 0.9 %, solución inyectable 1000 ml"
        };

    public FarmaciaClienteSimulado()
        : base(DepartamentoExterno.Farmacia, "FAR")
    {
    }

    public Task<MedicamentoCuadroBasico?> BuscarEnCuadroBasicoAsync(string clave, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (string.IsNullOrWhiteSpace(clave) || !CuadroBasicoSimulado.TryGetValue(clave, out string? descripcion))
        {
            return Task.FromResult<MedicamentoCuadroBasico?>(null);
        }

        return Task.FromResult<MedicamentoCuadroBasico?>(new MedicamentoCuadroBasico(clave, descripcion));
    }

    protected override string? EvaluarSolicitud(SolicitudMedicamento solicitud) =>
        !string.IsNullOrWhiteSpace(solicitud.ClaveCuadroBasico) && CuadroBasicoSimulado.ContainsKey(solicitud.ClaveCuadroBasico)
            ? null
            : "La clave no está en el Cuadro Básico (simulado).";
}
