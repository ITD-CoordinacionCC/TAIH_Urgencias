using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Urgencias.Application.CasosUso.Procedimientos.RegistrarConsentimientoInformado;
using Urgencias.Web.Comun;
using Urgencias.Web.Seguridad;

namespace Urgencias.Web.Controllers;

/// <summary>
/// Consentimiento informado para procedimientos de Quirófano (CU16).
/// </summary>
[ApiController]
[Route("api/consentimientos")]
public sealed class ConsentimientosController : ControllerBase
{
    private readonly ISender _sender;

    public ConsentimientosController(ISender sender)
    {
        _sender = sender;
    }

    /// <summary>
    /// CU16: Registra la carta de consentimiento informado (ya firmada en papel) de un procedimiento de Quirófano.
    /// </summary>
    [HttpPost]
    [Authorize(Policy = PoliticasSeguridad.SoloMedico)]
    public async Task<IActionResult> Registrar(
        [FromBody] RegistrarConsentimientoInformadoCommand command,
        CancellationToken cancellationToken)
    {
        var resultado = await _sender.Send(command, cancellationToken);

        if (!resultado.Exito)
        {
            var error = RespuestaErrorContrato.Unico(
                resultado.CodigoError ?? "ERROR_CONSENTIMIENTO",
                resultado.MensajeError ?? "No se pudo registrar el consentimiento informado.");

            return resultado.CodigoError switch
            {
                "FOLIO_NO_ENCONTRADO" => NotFound(error),
                "INGRESO_NO_ACTIVO" or "VALORACION_NO_INICIADA" => Conflict(error),
                _ => UnprocessableEntity(error)
            };
        }

        return Created(string.Empty, resultado.Valor);
    }
}
