using System.ComponentModel.DataAnnotations;
using MediatR;
using Microsoft.AspNetCore.Mvc;
using Urgencias.Application.CasosUso.Traslado.ConsultarDisponibilidadPiso;
using Urgencias.Application.CasosUso.Traslado.EnviarSolicitudPiso;
using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Domain.Enums;
using Urgencias.Web.Front;

namespace Urgencias.Web.Pages.Piso;

/// <summary>
/// CU25 en el front: el médico envía al paciente a Piso Hospitalario.
/// Los diagnósticos se toman del ingreso (CU13); aquí solo se elige servicio, prioridad y motivo.
/// </summary>
public sealed class SolicitarModel : PaginaUrgenciasModel
{
    private readonly ISender _sender;

    public SolicitarModel(ISender sender)
    {
        _sender = sender;
    }

    [BindProperty]
    public DatosSolicitud Datos { get; set; } = new();

    public IReadOnlyList<DisponibilidadPisoDto> Disponibilidad { get; private set; } = [];

    public EnviarSolicitudPisoResponse? Respuesta { get; private set; }

    public async Task OnGetAsync(string? folio, CancellationToken cancellationToken)
    {
        Datos.Folio = folio?.Trim() ?? string.Empty;
        await CargarDisponibilidadAsync(cancellationToken);
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken cancellationToken)
    {
        await CargarDisponibilidadAsync(cancellationToken);

        if (!ModelState.IsValid)
        {
            return Page();
        }

        var comando = new EnviarSolicitudPisoCommand(
            Datos.Folio.Trim(), Datos.ServicioDestino, Datos.EsUrgente, Datos.Motivo.Trim());

        var resultado = await EjecutarAsync(_sender, comando, cancellationToken);
        if (resultado is { Exito: true })
        {
            Respuesta = resultado.Valor;
        }

        return Page();
    }

    private async Task CargarDisponibilidadAsync(CancellationToken cancellationToken)
    {
        // La disponibilidad es informativa: si Piso no responde, la pantalla sigue funcionando.
        try
        {
            var resultado = await _sender.Send(new ConsultarDisponibilidadPisoQuery(), cancellationToken);
            Disponibilidad = resultado is { Exito: true, Valor: not null } ? resultado.Valor : [];
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested && ex is not OperationCanceledException)
        {
            Disponibilidad = [];
        }
    }

    public sealed class DatosSolicitud
    {
        [Required(ErrorMessage = "El folio de ingreso es obligatorio.")]
        [StringLength(30)]
        [Display(Name = "Folio de ingreso")]
        public string Folio { get; set; } = string.Empty;

        [Display(Name = "Servicio")]
        public ServicioDestinoPiso ServicioDestino { get; set; } = ServicioDestinoPiso.Hospitalizacion;

        [Display(Name = "Es urgente")]
        public bool EsUrgente { get; set; } = true;

        [Required(ErrorMessage = "Indica el motivo del ingreso a piso.")]
        [StringLength(500)]
        [Display(Name = "Motivo")]
        public string Motivo { get; set; } = string.Empty;
    }
}
