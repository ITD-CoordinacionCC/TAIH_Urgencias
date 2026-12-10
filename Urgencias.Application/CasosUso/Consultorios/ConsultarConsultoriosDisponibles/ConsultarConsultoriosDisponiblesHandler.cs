using MediatR;
using Urgencias.Application.Comun;
using Urgencias.Application.ModulosExternos;
using Urgencias.Application.ModulosExternos.Contratos;

namespace Urgencias.Application.CasosUso.Consultorios.ConsultarConsultoriosDisponibles;

public sealed class ConsultarConsultoriosDisponiblesHandler
    : IRequestHandler<ConsultarConsultoriosDisponiblesQuery, Resultado<IReadOnlyList<ConsultorioDisponibleDto>>>
{
    private readonly ITrabajoSocialCliente _trabajoSocialCliente;

    public ConsultarConsultoriosDisponiblesHandler(ITrabajoSocialCliente trabajoSocialCliente)
    {
        _trabajoSocialCliente = trabajoSocialCliente;
    }

    public async Task<Resultado<IReadOnlyList<ConsultorioDisponibleDto>>> Handle(
        ConsultarConsultoriosDisponiblesQuery request,
        CancellationToken cancellationToken)
    {
        var consultorios = await _trabajoSocialCliente.ObtenerConsultoriosDisponiblesAsync(cancellationToken);

        if (!string.IsNullOrWhiteSpace(request.Area))
        {
            var areaFiltro = request.Area.Trim();
            consultorios = consultorios
                .Where(c => c.Area.Contains(areaFiltro, StringComparison.OrdinalIgnoreCase))
                .ToList();
        }

        return Resultado<IReadOnlyList<ConsultorioDisponibleDto>>.Ok(consultorios);
    }
}
