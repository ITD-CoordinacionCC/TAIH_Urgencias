using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Urgencias.Application.CasosUso.Medicamentos.PrescribirMedicamento;
using Urgencias.Application.CasosUso.Medicamentos.RegistrarAdministracionMedicamento;
using Urgencias.Application.CasosUso.Medicamentos.ValidarAlergias;
using Urgencias.Web.Comun;
using Urgencias.Web.Seguridad;

namespace Urgencias.Web.Controllers;

/// <summary>
/// Endpoints de medicamentos en Urgencias (CU18, CU19 y CU20).
/// </summary>
[ApiController]
[Route("api/medicamentos")]
public sealed class MedicamentosController : ControllerBase
{
    private readonly ISender _sender;

    public MedicamentosController(ISender sender)
    {
        _sender = sender;
    }

    /// <summary>
    /// CU20: Registra un medicamento administrado al paciente (medicamento, dosis, vía y hora).
    /// </summary>
    [HttpPost("administraciones")]
    [Authorize(Policy = PoliticasSeguridad.SoloEnfermeria)]
    public async Task<IActionResult> RegistrarAdministracion(
        [FromBody] RegistrarAdministracionMedicamentoCommand command,
        CancellationToken cancellationToken)
    {
        var resultado = await _sender.Send(command, cancellationToken);

        if (!resultado.Exito)
        {
            return MapearErrorDeNegocio(resultado.CodigoError, resultado.MensajeError);
        }

        return Created(string.Empty, resultado.Valor);
    }

    /// <summary>
    /// CU18: Revisa las alergias del paciente (Expediente Clínico) contra un medicamento. Solo consulta.
    /// </summary>
    [HttpGet("alergias")]
    [Authorize(Policy = PoliticasSeguridad.SoloMedico)]
    public async Task<IActionResult> ValidarAlergias(
        [FromQuery] string folio,
        [FromQuery] string medicamento,
        CancellationToken cancellationToken)
    {
        var resultado = await _sender.Send(new ValidarAlergiasQuery(folio, medicamento), cancellationToken);

        if (!resultado.Exito)
        {
            return MapearErrorDeNegocio(resultado.CodigoError, resultado.MensajeError);
        }

        return Ok(resultado.Valor);
    }

    /// <summary>
    /// CU19: Prescribe medicamentos y manda la receta a Farmacia (simulada). 201 si Farmacia respondió,
    /// 202 si quedó pendiente de envío (reintentar con borradorId = recetaId).
    /// </summary>
    [HttpPost("recetas")]
    [Authorize(Policy = PoliticasSeguridad.SoloMedico)]
    public async Task<IActionResult> Prescribir(
        [FromBody] PrescribirMedicamentoCommand command,
        CancellationToken cancellationToken)
    {
        var resultado = await _sender.Send(command, cancellationToken);

        if (!resultado.Exito)
        {
            return MapearErrorDeNegocio(resultado.CodigoError, resultado.MensajeError);
        }

        if (resultado.Valor!.PendienteEnvio)
        {
            return Accepted(resultado.Valor);
        }

        return Created(string.Empty, resultado.Valor);
    }

    private IActionResult MapearErrorDeNegocio(string? codigo, string? mensaje)
    {
        var error = RespuestaErrorContrato.Unico(
            codigo ?? "ERROR_MEDICAMENTOS",
            mensaje ?? "No se pudo completar la operación de medicamentos.");

        return codigo switch
        {
            "FOLIO_NO_ENCONTRADO" => NotFound(error),
            "INGRESO_NO_ACTIVO" or "VALORACION_NO_INICIADA" or "ALERGIA_DETECTADA" => Conflict(error),
            "FARMACIA_NO_DISPONIBLE" => StatusCode(StatusCodes.Status503ServiceUnavailable, error),
            _ => UnprocessableEntity(error)
        };
    }
}
