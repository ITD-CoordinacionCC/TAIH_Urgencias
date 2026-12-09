using Urgencias.Application.ModulosExternos;
using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Domain.Enums;

namespace Urgencias.Infrastructure.ModulosExternos.Simulados;

/// <summary>
/// SIMULADO. Regla inventada solo para poder probar el caso de rechazo:
/// si se piden más unidades de las disponibles, Banco de Sangre rechaza.
/// </summary>
public sealed class BancoDeSangreClienteSimulado : ModuloExternoSimuladoBase<SolicitudHemoderivados>, IBancoDeSangreCliente
{
    private const int UnidadesDisponiblesSimuladas = 4;

    public BancoDeSangreClienteSimulado()
        : base(DepartamentoExterno.BancoDeSangre, "BS")
    {
    }

    protected override string? EvaluarSolicitud(SolicitudHemoderivados solicitud) =>
        solicitud.Unidades > UnidadesDisponiblesSimuladas
            ? $"Sin disponibilidad suficiente: solo hay {UnidadesDisponiblesSimuladas} unidades (simulado)."
            : null;
}
