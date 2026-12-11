using MediatR;
using Microsoft.AspNetCore.Mvc;
using Urgencias.Application.CasosUso.Imagenologia.ConsultarEstudioImagen;
using Urgencias.Application.CasosUso.Imagenologia.SolicitarEstudioImagen;
using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Domain.Enums;
using Urgencias.Web.Front;

namespace Urgencias.Web.Pages.Valoracion;

/// <summary>
/// Pantalla de B en el front (solo médico): CU22 solicitar estudio a Imagenología y consultar su estado e informe.
/// </summary>
public sealed class ImagenologiaModel : PaginaUrgenciasModel
{
    private readonly ISender _sender;

    public ImagenologiaModel(ISender sender)
    {
        _sender = sender;
    }

    [BindProperty(SupportsGet = true)]
    public string? Folio { get; set; }

    [BindProperty]
    public TipoEstudioImagen Estudio { get; set; } = TipoEstudioImagen.Radiografia;

    [BindProperty]
    public PrioridadEstudioImagen Prioridad { get; set; } = PrioridadEstudioImagen.Urgente;

    [BindProperty]
    public string? Indicaciones { get; set; }

    [BindProperty(SupportsGet = true)]
    public string? FolioEstudio { get; set; }

    public SolicitarEstudioImagenResponse? Solicitud { get; private set; }

    public EstadoEstudioImagenDto? EstadoEstudio { get; private set; }

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        Folio = Folio?.Trim();
        if (!string.IsNullOrWhiteSpace(FolioEstudio))
        {
            await ConsultarAsync(cancellationToken);
        }
    }

    public async Task<IActionResult> OnPostSolicitarAsync(CancellationToken cancellationToken)
    {
        ModelState.Clear();

        var comando = new SolicitarEstudioImagenCommand(
            Folio?.Trim() ?? string.Empty,
            Estudio,
            Prioridad,
            string.IsNullOrWhiteSpace(Indicaciones) ? null : Indicaciones.Trim());

        var resultado = await EjecutarAsync(_sender, comando, cancellationToken);
        if (resultado is { Exito: true })
        {
            Solicitud = resultado.Valor;
            FolioEstudio = Solicitud?.FolioSolicitudImagenologia ?? FolioEstudio;
            Indicaciones = null;
        }

        return Page();
    }

    private async Task ConsultarAsync(CancellationToken cancellationToken)
    {
        var resultado = await EjecutarAsync(_sender, new ConsultarEstudioImagenQuery(FolioEstudio!.Trim()), cancellationToken);
        if (resultado is { Exito: true })
        {
            EstadoEstudio = resultado.Valor;
        }
    }
}
