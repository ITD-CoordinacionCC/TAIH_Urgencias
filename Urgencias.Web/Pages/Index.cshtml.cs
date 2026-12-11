using MediatR;
using Urgencias.Application.CasosUso.Insumos.ConfirmarAlertaInsumo;
using Urgencias.Application.CasosUso.Insumos.ConsultarAlertasInsumos;
using Urgencias.Application.ModulosExternos;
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

    /// <summary>Alertas de insumos de Almacén (enfermería y médico). Null si Almacén no respondió.</summary>
    public IReadOnlyList<AlertaInsumoDto>? Alertas { get; private set; } = [];

    public string? AvisoAlerta { get; private set; }

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        // Solo se aceptan estados del catálogo; cualquier otro valor se ignora.
        if (Estado.HasValue && !Enum.IsDefined(Estado.Value))
        {
            Estado = null;
        }

        await CargarAsync(cancellationToken);
    }

    /// <summary>Enfermería confirma (acusa) una alerta de Almacén a su nombre.</summary>
    public async Task<IActionResult> OnPostConfirmarAlertaAsync(string? alertaId, CancellationToken cancellationToken)
    {
        if (!SesionFront.EsEnfermeria(User))
        {
            return Forbid();
        }

        var resultado = await EjecutarAsync(_sender, new ConfirmarAlertaInsumoCommand(alertaId ?? string.Empty), cancellationToken);
        if (resultado is { Exito: true, Valor: not null })
        {
            AvisoAlerta = $"Confirmaste la alerta {resultado.Valor.AlertaId}. Almacén ya sabe que Urgencias la recibió.";
        }

        await CargarAsync(cancellationToken);
        return Page();
    }

    private async Task CargarAsync(CancellationToken cancellationToken)
    {
        var resultado = await EjecutarAsync(_sender, new ConsultarTableroEsperaQuery(Estado), cancellationToken);
        if (resultado is { Exito: true, Valor: not null })
        {
            Pacientes = resultado.Valor;
        }

        if (SesionFront.EsPersonalClinico(User))
        {
            // Las alertas son informativas: si Almacén no responde, el tablero sigue funcionando.
            try
            {
                var alertas = await _sender.Send(new ConsultarAlertasInsumosQuery(), cancellationToken);
                Alertas = alertas.Exito ? alertas.Valor : null;
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested && ex is not OperationCanceledException)
            {
                Alertas = null;
            }
        }
    }
}
