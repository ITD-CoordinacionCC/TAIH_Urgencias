using MediatR;
using Microsoft.AspNetCore.Mvc;
using Urgencias.Application.CasosUso.Atencion.ConsultarHistorialAtencion;
using Urgencias.Web.Front;

namespace Urgencias.Web.Pages.Atencion;

/// <summary>CU28 en el front (enfermería y médico): línea de tiempo de la atención de un folio.</summary>
public sealed class HistorialModel : PaginaUrgenciasModel
{
    private readonly ISender _sender;

    public HistorialModel(ISender sender)
    {
        _sender = sender;
    }

    [BindProperty(SupportsGet = true)]
    public string? Folio { get; set; }

    public HistorialAtencionDto? Historial { get; private set; }

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(Folio))
        {
            return;
        }

        var resultado = await EjecutarAsync(_sender, new ConsultarHistorialAtencionQuery(Folio.Trim()), cancellationToken);
        if (resultado is { Exito: true })
        {
            Historial = resultado.Valor;
        }
    }
}
