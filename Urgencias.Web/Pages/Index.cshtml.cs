using MediatR;
using Microsoft.AspNetCore.Mvc;
using Urgencias.Application.CasosUso.Triage.ConsultarTableroEspera;
using Urgencias.Domain.Enums;
using Urgencias.Web.Front;

namespace Urgencias.Web.Pages;

/// <summary>
/// CU10 en el front: tablero de espera real (lee de los nodos secundarios de MongoDB vía MediatR).
/// </summary>
public sealed class IndexModel : PaginaUrgenciasModel
{
    private readonly ISender _sender;

    public IndexModel(ISender sender)
    {
        _sender = sender;
    }

    [BindProperty(SupportsGet = true)]
    public EstadoIngresoUrgencias? Estado { get; set; }

    public IReadOnlyList<PacienteTableroDto> Pacientes { get; private set; } = [];

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        // Solo se aceptan estados del catálogo; cualquier otro valor se ignora.
        if (Estado.HasValue && !Enum.IsDefined(Estado.Value))
        {
            Estado = null;
        }

        var resultado = await EjecutarAsync(_sender, new ConsultarTableroEsperaQuery(Estado), cancellationToken);
        if (resultado is { Exito: true, Valor: not null })
        {
            Pacientes = resultado.Valor;
        }
    }
}
