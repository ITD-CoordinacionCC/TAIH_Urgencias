using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Urgencias.Application.CasosUso.Egreso.ConsultarReporteAtencion;
using Urgencias.Application.CasosUso.Egreso.EgresarPaciente;
using Urgencias.Application.CasosUso.Egreso.ReenviarReporteAtencion;
using Urgencias.Web.Comun;
using Urgencias.Web.Seguridad;

namespace Urgencias.Web.Controllers;

/// <summary>
/// Endpoints de egreso (Persona C): CU26 egresar y CU29 reporte de atención a Expediente Clínico.
/// </summary>
[ApiController]
[Route("api/egreso")]
public sealed class EgresoController : ControllerBase
{
    private readonly ISender _sender;

    public EgresoController(ISender sender)
    {
        _sender = sender;
    }

    /// <summary>
    /// CU26: Egresa al paciente y manda el reporte a Expediente. 201 si Expediente lo recibió;
    /// 202 si el egreso quedó guardado pero el reporte está pendiente o fue rechazado.
    /// </summary>
    [HttpPost]
    [Authorize(Policy = PoliticasSeguridad.SoloMedico)]
    public async Task<IActionResult> Egresar(
        [FromBody] EgresarPacienteCommand command,
        CancellationToken cancellationToken)
    {
        var resultado = await _sender.Send(command, cancellationToken);

        if (!resultado.Exito)
        {
            return MapearError(resultado.CodigoError, resultado.MensajeError);
        }

        return resultado.Valor!.EstadoEnvioExpediente == "ENVIADO"
            ? Created(string.Empty, resultado.Valor)
            : Accepted(resultado.Valor);
    }

    /// <summary>CU29: Reporte de atención de un folio egresado y el estado de su envío.</summary>
    [HttpGet("reportes/{folio}")]
    [Authorize(Policy = PoliticasSeguridad.PersonalClinico)]
    public async Task<IActionResult> ConsultarReporte(string folio, CancellationToken cancellationToken)
    {
        var resultado = await _sender.Send(new ConsultarReporteAtencionQuery(folio), cancellationToken);

        if (!resultado.Exito)
        {
            return MapearError(resultado.CodigoError, resultado.MensajeError);
        }

        return Ok(resultado.Valor);
    }

    /// <summary>CU29: Reenvía el reporte pendiente o rechazado (misma claveOrigen, sin duplicar).</summary>
    [HttpPost("reportes/{folio}/reenvio")]
    [Authorize(Policy = PoliticasSeguridad.SoloMedico)]
    public async Task<IActionResult> ReenviarReporte(string folio, CancellationToken cancellationToken)
    {
        var resultado = await _sender.Send(new ReenviarReporteAtencionCommand(folio), cancellationToken);

        if (!resultado.Exito)
        {
            return MapearError(resultado.CodigoError, resultado.MensajeError);
        }

        return Ok(resultado.Valor);
    }

    private IActionResult MapearError(string? codigo, string? mensaje)
    {
        var error = RespuestaErrorContrato.Unico(
            codigo ?? "ERROR_EGRESO",
            mensaje ?? "No se pudo completar la operación de egreso.");

        return codigo switch
        {
            "FOLIO_NO_ENCONTRADO" => NotFound(error),
            "INGRESO_NO_ACTIVO" or "VALORACION_NO_INICIADA" or "DIAGNOSTICO_REQUERIDO"
                or "TRASLADO_NO_SOLICITADO" or "DESTINO_TRASLADO_NO_COINCIDE"
                or "INGRESO_NO_EGRESADO" or "REPORTE_YA_ENVIADO" => Conflict(error),
            _ => UnprocessableEntity(error)
        };
    }
}
