using MediatR;
using Microsoft.AspNetCore.Mvc;
using Urgencias.Application.CasosUso.Traslado.ConsultarSolicitudPiso;
using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Web.Front;

namespace Urgencias.Web.Pages.Piso;

/// <summary>CU25 (seguimiento): estado de la solicitud en Piso por su folio.</summary>
public sealed class EstadoModel : PaginaUrgenciasModel
{
    private readonly ISender _sender;

    public EstadoModel(ISender sender)
    {
        _sender = sender;
    }

    [BindProperty(SupportsGet = true)]
    public string? Folio { get; set; }

    public EstadoSolicitudIngresoPisoDto? Solicitud { get; private set; }

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(Folio))
        {
            return;
        }

        var resultado = await EjecutarAsync(_sender, new ConsultarSolicitudPisoQuery(Folio.Trim()), cancellationToken);
        if (resultado is { Exito: true })
        {
            Solicitud = resultado.Valor;
        }
    }
}
