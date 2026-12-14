using MediatR;
using Microsoft.AspNetCore.Mvc;
using Urgencias.Application.CasosUso.SolicitudesExternas.ActualizarEstadoSolicitudes;
using Urgencias.Web.Front;

namespace Urgencias.Web.Pages.Atencion;

/// <summary>
/// Pantalla de B en el front (médico y enfermería): CU23 estado de lo que se pidió a Banco de Sangre,
/// Imagenología, Almacén y Farmacia. "Actualizar" vuelve a preguntar a cada módulo (POST: guarda el estado).
/// CU23 no reintenta envíos pendientes: se enlaza a la pantalla de cada caso.
/// </summary>
public sealed class SolicitudesModel : PaginaUrgenciasModel
{
    private readonly ISender _sender;

    public SolicitudesModel(ISender sender)
    {
        _sender = sender;
    }

    [BindProperty(SupportsGet = true)]
    public string? Folio { get; set; }

    public EstadoSolicitudesResponse? Estado { get; private set; }

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        Folio = Folio?.Trim();
        if (!string.IsNullOrWhiteSpace(Folio))
        {
            await ConsultarAsync(cancellationToken);
        }
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken cancellationToken)
    {
        ModelState.Clear();
        await ConsultarAsync(cancellationToken);
        return Page();
    }

    private async Task ConsultarAsync(CancellationToken cancellationToken)
    {
        var resultado = await EjecutarAsync(_sender, new ActualizarEstadoSolicitudesCommand(Folio?.Trim() ?? string.Empty), cancellationToken);
        if (resultado is { Exito: true })
        {
            Estado = resultado.Valor;
        }
    }
}
