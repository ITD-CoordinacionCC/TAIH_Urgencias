using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Urgencias.Application.CasosUso.Traslado.ConsultarDisponibilidadPiso;
using Urgencias.Application.CasosUso.Traslado.ConsultarProcedimientosQuirofano;
using Urgencias.Application.CasosUso.Traslado.ConsultarSolicitudCirugia;
using Urgencias.Application.CasosUso.Traslado.ConsultarSolicitudPiso;
using Urgencias.Application.CasosUso.Traslado.EnviarSolicitudCirugia;
using Urgencias.Application.CasosUso.Traslado.EnviarSolicitudPiso;
using Urgencias.Web.Comun;
using Urgencias.Web.Seguridad;

namespace Urgencias.Web.Controllers;

/// <summary>
/// Endpoints de Referencia y traslado (Actividad 7).
/// CU24: solicitud de cirugía a Quirófano. CU25: envío del paciente a Piso Hospitalario.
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

    /// <summary>
    /// CU25: lugares disponibles en Piso Hospitalario por servicio.
    /// </summary>
    [HttpGet("piso/disponibilidad")]
    [Authorize(Policy = PoliticasSeguridad.PersonalClinico)]
    public async Task<IActionResult> ConsultarDisponibilidadPiso(CancellationToken cancellationToken)
    {
        var resultado = await _sender.Send(new ConsultarDisponibilidadPisoQuery(), cancellationToken);

        if (!resultado.Exito)
        {
            return MapearError(resultado.CodigoError, resultado.MensajeError);
        }

        return Ok(resultado.Valor);
    }

    /// <summary>
    /// CU25: envía al paciente a Piso (hospitalización o terapia intensiva).
    /// 201 si Piso la registró; 202 si quedó pendiente de reenviarse (sin duplicarse).
    /// </summary>
    [HttpPost("piso/solicitudes")]
    [Authorize(Policy = PoliticasSeguridad.SoloMedico)]
    public async Task<IActionResult> EnviarSolicitudPiso(
        [FromBody] EnviarSolicitudPisoCommand command,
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
    /// CU25 (seguimiento): estado de la solicitud en Piso por su folio.
    /// </summary>
    [HttpGet("piso/solicitudes/{folioSolicitud}")]
    [Authorize(Policy = PoliticasSeguridad.PersonalClinico)]
    public async Task<IActionResult> ConsultarSolicitudPiso(
        string folioSolicitud,
        CancellationToken cancellationToken)
    {
        var resultado = await _sender.Send(new ConsultarSolicitudPisoQuery(folioSolicitud), cancellationToken);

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
            mensaje ?? "No se pudo completar la operación de traslado.");

        return codigo switch
        {
            "FOLIO_NO_ENCONTRADO" or "SOLICITUD_QUIROFANO_NO_ENCONTRADA" or "SOLICITUD_PISO_NO_ENCONTRADA" => NotFound(error),
            "INGRESO_NO_ACTIVO" or "TRASLADO_YA_SOLICITADO" => Conflict(error),
            "QUIROFANO_NO_DISPONIBLE" or "PISO_NO_DISPONIBLE" => StatusCode(StatusCodes.Status503ServiceUnavailable, error),
            _ => UnprocessableEntity(error)
        };
    }
}
