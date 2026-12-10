using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Urgencias.Application.CasosUso.Traslado.ConsultarProcedimientosQuirofano;
using Urgencias.Application.CasosUso.Traslado.ConsultarSolicitudCirugia;
using Urgencias.Application.CasosUso.Traslado.EnviarSolicitudCirugia;
using Urgencias.Web.Comun;
using Urgencias.Web.Seguridad;

namespace Urgencias.Web.Controllers;

/// <summary>
/// Endpoints de Referencia y traslado (Actividad 7). CU24: solicitud de cirugía a Quirófano.
/// </summary>
[ApiController]
[Route("api/traslado")]
public sealed class TrasladoController : ControllerBase
{
    private readonly ISender _sender;

    public TrasladoController(ISender sender)
    {
        _sender = sender;
    }

    /// <summary>
    /// CU24: catálogo de procedimientos de Quirófano para elegir la clave a solicitar.
    /// </summary>
    [HttpGet("quirofano/procedimientos")]
    [Authorize(Policy = PoliticasSeguridad.SoloMedico)]
    public async Task<IActionResult> ConsultarProcedimientos(CancellationToken cancellationToken)
    {
        var resultado = await _sender.Send(new ConsultarProcedimientosQuirofanoQuery(), cancellationToken);

        if (!resultado.Exito)
        {
            return MapearError(resultado.CodigoError, resultado.MensajeError);
        }

        return Ok(resultado.Valor);
    }

    /// <summary>
    /// CU24: envía la solicitud de cirugía. 201 si Quirófano la registró;
    /// 202 si Quirófano no respondió y quedó pendiente de reenviarse (sin duplicarse).
    /// </summary>
    [HttpPost("quirofano/solicitudes")]
    [Authorize(Policy = PoliticasSeguridad.SoloMedico)]
    public async Task<IActionResult> EnviarSolicitudCirugia(
        [FromBody] EnviarSolicitudCirugiaCommand command,
        CancellationToken cancellationToken)
    {
        var resultado = await _sender.Send(command, cancellationToken);

        if (!resultado.Exito)
        {
            return MapearError(resultado.CodigoError, resultado.MensajeError);
        }

        if (resultado.Valor!.Pendiente)
        {
            return Accepted(resultado.Valor);
        }

        return Created(string.Empty, resultado.Valor);
    }

    /// <summary>
    /// CU24 (seguimiento): consulta en Quirófano el estado de la solicitud por su folio.
    /// </summary>
    [HttpGet("quirofano/solicitudes/{folioSolicitud}")]
    [Authorize(Policy = PoliticasSeguridad.PersonalClinico)]
    public async Task<IActionResult> ConsultarSolicitudCirugia(
        string folioSolicitud,
        CancellationToken cancellationToken)
    {
        var resultado = await _sender.Send(new ConsultarSolicitudCirugiaQuery(folioSolicitud), cancellationToken);

        if (!resultado.Exito)
        {
            return MapearError(resultado.CodigoError, resultado.MensajeError);
        }

        return Ok(resultado.Valor);
    }

    private IActionResult MapearError(string? codigo, string? mensaje)
    {
        var error = RespuestaErrorContrato.Unico(
            codigo ?? "ERROR_TRASLADO",
            mensaje ?? "No se pudo completar la operación con Quirófano.");

        return codigo switch
        {
            "FOLIO_NO_ENCONTRADO" or "SOLICITUD_QUIROFANO_NO_ENCONTRADA" => NotFound(error),
            "INGRESO_NO_ACTIVO" => Conflict(error),
            "QUIROFANO_NO_DISPONIBLE" => StatusCode(StatusCodes.Status503ServiceUnavailable, error),
            _ => UnprocessableEntity(error)
        };
    }
}
