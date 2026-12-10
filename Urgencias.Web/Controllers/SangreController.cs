using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Urgencias.Application.CasosUso.Sangre.ActualizarSolicitudSangre;
using Urgencias.Application.CasosUso.Sangre.ConsultarDisponibilidadSangre;
using Urgencias.Application.CasosUso.Sangre.SolicitarAdicionalesSangre;
using Urgencias.Application.CasosUso.Sangre.SolicitarSangreEstabilizacion;
using Urgencias.Domain.Enums;
using Urgencias.Web.Comun;
using Urgencias.Web.Seguridad;

namespace Urgencias.Web.Controllers;

/// <summary>
/// Endpoints de sangre de estabilización con Banco de Sangre (CU15).
/// </summary>
[ApiController]
[Route("api/sangre")]
public sealed class SangreController : ControllerBase
{
    private readonly ISender _sender;

    public SangreController(ISender sender)
    {
        _sender = sender;
    }

    /// <summary>
    /// CU15: Solicita un componente a Banco de Sangre. 201 si Banco lo recibió,
    /// 202 si Banco no respondió y quedó pendiente (reintentar con los mismos datos).
    /// </summary>
    [HttpPost("solicitudes")]
    [Authorize(Policy = PoliticasSeguridad.SoloMedico)]
    public async Task<IActionResult> Solicitar(
        [FromBody] SolicitarSangreEstabilizacionCommand command,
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

    /// <summary>
    /// CU15: Pide unidades adicionales sobre un folio de Banco ya creado.
    /// </summary>
    [HttpPost("solicitudes/adicionales")]
    [Authorize(Policy = PoliticasSeguridad.SoloMedico)]
    public async Task<IActionResult> SolicitarAdicionales(
        [FromBody] SolicitarAdicionalesSangreCommand command,
        CancellationToken cancellationToken)
    {
        var resultado = await _sender.Send(command, cancellationToken);

        if (!resultado.Exito)
        {
            return MapearErrorDeNegocio(resultado.CodigoError, resultado.MensajeError);
        }

        return Ok(resultado.Valor);
    }

    /// <summary>
    /// CU15/CU23: Pregunta a Banco el estado y las unidades entregadas, y lo guarda en el ingreso.
    /// </summary>
    [HttpPost("solicitudes/actualizar")]
    [Authorize(Policy = PoliticasSeguridad.PersonalClinico)]
    public async Task<IActionResult> Actualizar(
        [FromBody] ActualizarSolicitudSangreCommand command,
        CancellationToken cancellationToken)
    {
        var resultado = await _sender.Send(command, cancellationToken);

        if (!resultado.Exito)
        {
            return MapearErrorDeNegocio(resultado.CodigoError, resultado.MensajeError);
        }

        return Ok(resultado.Valor);
    }

    /// <summary>
    /// Apoyo de CU15: disponibilidad del componente para el grupo y Rh del paciente.
    /// </summary>
    [HttpGet("disponibilidad")]
    [Authorize(Policy = PoliticasSeguridad.SoloMedico)]
    public async Task<IActionResult> ConsultarDisponibilidad(
        [FromQuery] string folio,
        [FromQuery] ComponenteSanguineo componente,
        CancellationToken cancellationToken)
    {
        var resultado = await _sender.Send(new ConsultarDisponibilidadSangreQuery(folio, componente), cancellationToken);

        if (!resultado.Exito)
        {
            return MapearErrorDeNegocio(resultado.CodigoError, resultado.MensajeError);
        }

        return Ok(resultado.Valor);
    }

    private IActionResult MapearErrorDeNegocio(string? codigo, string? mensaje)
    {
        var error = RespuestaErrorContrato.Unico(
            codigo ?? "ERROR_BANCO_SANGRE",
            mensaje ?? "No se pudo completar la operación con Banco de Sangre.");

        return codigo switch
        {
            "FOLIO_NO_ENCONTRADO" or "SOLICITUD_SANGRE_NO_ENCONTRADA" => NotFound(error),
            "INGRESO_NO_ACTIVO" or "TRIAGE_PENDIENTE" or "SOLICITUD_SANGRE_EXISTENTE"
                or "SOLICITUD_SANGRE_PENDIENTE" or "SOLICITUD_SANGRE_CERRADA" => Conflict(error),
            "BANCO_NO_DISPONIBLE" => StatusCode(StatusCodes.Status503ServiceUnavailable, error),
            _ => UnprocessableEntity(error)
        };
    }
}
