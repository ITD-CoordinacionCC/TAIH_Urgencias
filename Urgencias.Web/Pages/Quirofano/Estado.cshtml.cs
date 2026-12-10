using MediatR;
using Microsoft.AspNetCore.Mvc;
using Urgencias.Application.CasosUso.Traslado.ConsultarSolicitudCirugia;
using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Web.Front;

namespace Urgencias.Web.Pages.Quirofano;

/// <summary>
/// CU24 (seguimiento): consulta en Quirófano el estado de una solicitud por su folio.
/// Médico y Enfermería (lo verifica el AuthorizationBehavior de MediatR).
/// </summary>
public sealed class EstadoModel : PaginaUrgenciasModel
{
    private readonly ISender _sender;

    public EstadoModel(ISender sender)
    {
        _sender = sender;
    }

    [BindProperty(SupportsGet = true)]
    public string? Folio { get; set; }

    public EstadoSolicitudCirugiaDto? Solicitud { get; private set; }

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(Folio))
        {
            return;
        }

        var resultado = await EjecutarAsync(_sender, new ConsultarSolicitudCirugiaQuery(Folio.Trim()), cancellationToken);
        if (resultado is { Exito: true })
        {
            Solicitud = resultado.Valor;
        }
    }
}
