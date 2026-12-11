using MediatR;
using Microsoft.AspNetCore.Mvc;
using Urgencias.Application.CasosUso.Egreso.ConsultarReporteAtencion;
using Urgencias.Application.CasosUso.Egreso.ReenviarReporteAtencion;
using Urgencias.Web.Front;

namespace Urgencias.Web.Pages.Egreso;

/// <summary>CU29 en el front: ver el reporte de atención enviado a Expediente y reenviarlo si quedó pendiente.</summary>
public sealed class ReporteModel : PaginaUrgenciasModel
{
    private readonly ISender _sender;

    public ReporteModel(ISender sender)
    {
        _sender = sender;
    }

    [BindProperty(SupportsGet = true)]
    public string? Folio { get; set; }

    public ReporteAtencionConEnvioDto? Reporte { get; private set; }

    public ReenviarReporteAtencionResponse? Reenvio { get; private set; }

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        await CargarAsync(cancellationToken);
    }

    public async Task<IActionResult> OnPostReenviarAsync(CancellationToken cancellationToken)
    {
        ModelState.Clear();

        var resultado = await EjecutarAsync(_sender, new ReenviarReporteAtencionCommand(Folio?.Trim() ?? string.Empty), cancellationToken);
        if (resultado is { Exito: true })
        {
            Reenvio = resultado.Valor;
        }

        await CargarAsync(cancellationToken);
        return Page();
    }

    private async Task CargarAsync(CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(Folio))
        {
            return;
        }

        var resultado = await EjecutarAsync(_sender, new ConsultarReporteAtencionQuery(Folio.Trim()), cancellationToken);
        if (resultado is { Exito: true })
        {
            Reporte = resultado.Valor;
        }
    }
}
