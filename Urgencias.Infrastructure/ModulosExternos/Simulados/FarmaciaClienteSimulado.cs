using Urgencias.Application.ModulosExternos;
using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Domain.Comun;
using Urgencias.Domain.Enums;

namespace Urgencias.Infrastructure.ModulosExternos.Simulados;

/// <summary>
/// SIMULADO. El Cuadro Básico real lo tiene Farmacia; estas claves (SIM-MED-...) y existencias son inventadas
/// y solo sirven para probar mientras no exista su API. Las existencias son fijas (no se descuentan).
/// No guarda estado: el resultado viaja en el folio (sufijo -P parcial, -R rechazada), así funciona
/// igual en las 3 réplicas de la API y después de reiniciar.
/// </summary>
public sealed class FarmaciaClienteSimulado : IFarmaciaCliente
{
    private const string PrefijoFolio = "FAR-SIM-";
    private const string SufijoParcial = "-P";
    private const string SufijoRechazada = "-R";
    private const string MensajeParcial = "Existencia insuficiente: se entrega lo disponible y un vale por lo faltante (simulado).";

    private static readonly IReadOnlyDictionary<string, (string Descripcion, int Existencia)> CuadroBasicoSimulado =
        new Dictionary<string, (string Descripcion, int Existencia)>(StringComparer.OrdinalIgnoreCase)
        {
            // Claves CNIS reales sembradas en TAIH_Farmacias (compatibilidad con el combo de Medicamentos)
            ["010000010400"] = ("Paracetamol 500 mg, tableta", 200),
            ["010000061100"] = ("Epinefrina 1 mg / 1 mL, solución inyectable", 50),
            ["010000104200"] = ("Metformina 850 mg, tableta", 100),
            ["010000024200"] = ("Propofol 200 mg / 20 mL, emulsión inyectable", 20),
            ["010000210200"] = ("Morfina (Sulfato) 10 mg / 1 mL, solución inyectable", 15),
            ["010000415000"] = ("Insulina Glargina 100 UI / mL, pluma prellenada", 30),
            ["010000382000"] = ("Albúmina Humana 20%, frasco 50 mL", 10),
            // Claves heredadas del simulador original (conservadas para compatibilidad de pruebas)
            ["SIM-MED-001"] = ("Paracetamol 500 mg, tableta", 200),
            ["SIM-MED-002"] = ("Ketorolaco 30 mg/ml, solución inyectable", 20),
            ["SIM-MED-003"] = ("Ceftriaxona 1 g, solución inyectable", 4),
            ["SIM-MED-004"] = ("Omeprazol 40 mg, solución inyectable", 0),
            ["SIM-MED-005"] = ("Cloruro de sodio 0.9 %, solución inyectable 1000 ml", 50),
            ["SIM-MED-006"] = ("Bencilpenicilina procaínica 800 000 UI, suspensión inyectable", 10)
        };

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

        // Misma ClaveOrigen y mismas partidas = mismo folio: reintentar no duplica.
        var folioBase = $"{PrefijoFolio}{solicitud.ClaveOrigen.ToString("N")[..12].ToUpperInvariant()}";

        var desconocidas = solicitud.Partidas
            .Where(p => !CuadroBasicoSimulado.ContainsKey(p.ClaveCuadroBasico))
            .Select(p => p.ClaveCuadroBasico)
            .ToList();

        if (desconocidas.Count > 0)
        {
            return Task.FromResult(new AcuseRecetaFarmacia(
                folioBase + SufijoRechazada,
                CodigosFarmacia.EstadoRechazada,
                [],
                $"Claves fuera del Cuadro Básico (simulado): {string.Join(", ", desconocidas)}."));
        }

        var partidas = solicitud.Partidas
            .Select(p => new PartidaSurtidaFarmacia(
                p.ClaveCuadroBasico,
                p.Cantidad,
                Math.Min(p.Cantidad, CuadroBasicoSimulado[p.ClaveCuadroBasico].Existencia)))
            .ToList();

        var acuse = partidas.TrueForAll(p => p.Surtida >= p.Solicitada)
            ? new AcuseRecetaFarmacia(folioBase, CodigosFarmacia.EstadoListaParaRecoger, partidas, null)
            : new AcuseRecetaFarmacia(folioBase + SufijoParcial, CodigosFarmacia.EstadoParcialConVale, partidas, MensajeParcial);

        return Task.FromResult(acuse);
    }

    /// <summary>
    /// Regresa el estado según el folio. Las partidas van vacías: el simulador no las guarda
    /// (CU23 conserva lo surtido que ya tenía).
    /// </summary>
    public Task<AcuseRecetaFarmacia?> ConsultarRecetaAsync(string folioFarmacia, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (string.IsNullOrWhiteSpace(folioFarmacia))
        {
            return Task.FromResult<AcuseRecetaFarmacia?>(null);
        }

        var folio = folioFarmacia.Trim();
        if (!folio.StartsWith(PrefijoFolio, StringComparison.Ordinal))
        {
            return Task.FromResult<AcuseRecetaFarmacia?>(null);
        }

        AcuseRecetaFarmacia acuse;
        if (folio.EndsWith(SufijoRechazada, StringComparison.Ordinal))
        {
            acuse = new AcuseRecetaFarmacia(folio, CodigosFarmacia.EstadoRechazada, [], "Receta rechazada (simulado).");
        }
        else if (folio.EndsWith(SufijoParcial, StringComparison.Ordinal))
        {
            acuse = new AcuseRecetaFarmacia(folio, CodigosFarmacia.EstadoParcialConVale, [], MensajeParcial);
        }
        else
        {
            acuse = new AcuseRecetaFarmacia(folio, CodigosFarmacia.EstadoListaParaRecoger, [], null);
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
}
