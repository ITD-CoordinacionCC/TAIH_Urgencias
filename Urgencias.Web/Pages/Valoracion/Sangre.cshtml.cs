using MediatR;
using Microsoft.AspNetCore.Mvc;
using Urgencias.Application.CasosUso.Sangre.ActualizarSolicitudSangre;
using Urgencias.Application.CasosUso.Sangre.ConsultarDisponibilidadSangre;
using Urgencias.Application.CasosUso.Sangre.SolicitarAdicionalesSangre;
using Urgencias.Application.CasosUso.Sangre.SolicitarSangreEstabilizacion;
using Urgencias.Domain.Enums;
using Urgencias.Web.Front;

namespace Urgencias.Web.Pages.Valoracion;

/// <summary>
/// Pantalla de B en el front (solo médico): CU15 sangre de estabilización con Banco de Sangre.
/// Disponibilidad, solicitud, unidades adicionales y consulta del estado por folio de Banco.
/// </summary>
public sealed class SangreModel : PaginaUrgenciasModel
{
    private readonly ISender _sender;

    public SangreModel(ISender sender)
    {
        _sender = sender;
    }

    [BindProperty(SupportsGet = true)]
    public string? Folio { get; set; }

    [BindProperty]
    public ComponenteSanguineo Componente { get; set; } = ComponenteSanguineo.Eritrocitos;

    [BindProperty]
    public int Cantidad { get; set; } = 1;

    [BindProperty]
    public PrioridadSangre Prioridad { get; set; } = PrioridadSangre.Urgente;

    [BindProperty]
    public string? FolioBancoSangre { get; set; }

    public DisponibilidadSangreResponse? Disponibilidad { get; private set; }

    public SolicitudSangreResponse? Solicitud { get; private set; }

    public void OnGet()
    {
        Folio = Folio?.Trim();
    }

    public async Task<IActionResult> OnPostDisponibilidadAsync(CancellationToken cancellationToken)
    {
        ModelState.Clear();
        var resultado = await EjecutarAsync(_sender, new ConsultarDisponibilidadSangreQuery(FolioActual(), Componente), cancellationToken);
        Disponibilidad = resultado is { Exito: true } ? resultado.Valor : null;
        return Page();
    }

    public async Task<IActionResult> OnPostSolicitarAsync(CancellationToken cancellationToken)
    {
        ModelState.Clear();
        var resultado = await EjecutarAsync(
            _sender, new SolicitarSangreEstabilizacionCommand(FolioActual(), Componente, Cantidad, Prioridad), cancellationToken);
        GuardarSolicitud(resultado?.Exito == true ? resultado.Valor : null);
        return Page();
    }

    public async Task<IActionResult> OnPostAdicionalesAsync(CancellationToken cancellationToken)
    {
        ModelState.Clear();
        var resultado = await EjecutarAsync(
            _sender, new SolicitarAdicionalesSangreCommand(FolioActual(), FolioBancoSangre?.Trim() ?? string.Empty, Cantidad), cancellationToken);
        GuardarSolicitud(resultado?.Exito == true ? resultado.Valor : null);
        return Page();
    }

    public async Task<IActionResult> OnPostEstadoAsync(CancellationToken cancellationToken)
    {
        ModelState.Clear();
        var resultado = await EjecutarAsync(
            _sender, new ActualizarSolicitudSangreCommand(FolioActual(), FolioBancoSangre?.Trim() ?? string.Empty), cancellationToken);
        GuardarSolicitud(resultado?.Exito == true ? resultado.Valor : null);
        return Page();
    }

    private string FolioActual() => Folio?.Trim() ?? string.Empty;

    private void GuardarSolicitud(SolicitudSangreResponse? respuesta)
    {
        Solicitud = respuesta;
        if (respuesta?.FolioBancoSangre is { } folioBanco)
        {
            FolioBancoSangre = folioBanco;
        }
    }
}
