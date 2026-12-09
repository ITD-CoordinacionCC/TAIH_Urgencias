using Urgencias.Application.ModulosExternos;
using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Domain.Enums;

namespace Urgencias.Infrastructure.ModulosExternos.Simulados;

/// <summary>
/// SIMULADO. El catálogo real de insumos lo tiene Almacén; estas claves (SIM-INS-...) son inventadas
/// y solo sirven para probar mientras no exista su API.
/// </summary>
public sealed class AlmacenClienteSimulado : ModuloExternoSimuladoBase<SolicitudInsumos>, IAlmacenCliente
{
    private static readonly IReadOnlyDictionary<string, string> InsumosSimulados =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["SIM-INS-001"] = "Gasa estéril 10 x 10 cm",
            ["SIM-INS-002"] = "Sutura de nylon 3-0",
            ["SIM-INS-003"] = "Catéter venoso periférico 18 G",
            ["SIM-INS-004"] = "Jeringa desechable 10 ml",
            ["SIM-INS-005"] = "Venda elástica 10 cm"
        };

    public AlmacenClienteSimulado()
        : base(DepartamentoExterno.Almacen, "ALM")
    {
    }

    protected override string? EvaluarSolicitud(SolicitudInsumos solicitud) =>
        !string.IsNullOrWhiteSpace(solicitud.ClaveInsumo) && InsumosSimulados.ContainsKey(solicitud.ClaveInsumo)
            ? null
            : "El insumo no existe en el catálogo de Almacén (simulado).";
}
