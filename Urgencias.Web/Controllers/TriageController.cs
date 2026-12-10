using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OutputCaching;
using Urgencias.Application.CasosUso.Triage.AsignarPacienteAConsultorio;
using Urgencias.Application.CasosUso.Triage.ClasificarPrioridad;
using Urgencias.Application.CasosUso.Triage.ConsultarTableroEspera;
using Urgencias.Application.CasosUso.Triage.RegistrarSignosVitales;
using Urgencias.Domain.Enums;
using Urgencias.Web.Comun;
using Urgencias.Web.Seguridad;

namespace Urgencias.Web.Controllers;

/// <summary>
/// Endpoints del subdominio de Triage (CU07 a CU10).
/// </summary>
[ApiController]
[Route("api/triage")]
public sealed class TriageController : ControllerBase
{
    private readonly ISender _sender;

    public TriageController(ISender sender)
    {
        _sender = sender;
    }

    /// <summary>
    /// CU07: Registra signos vitales de un ingreso activo, rechazando valores fisiológicamente imposibles.
    /// </summary>
    [HttpPost("signos-vitales")]
    [Authorize(Policy = PoliticasSeguridad.PersonalClinico)]
    public async Task<IActionResult> RegistrarSignosVitales(
        [FromBody] RegistrarSignosVitalesCommand command,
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
    /// CU08: Clasifica o reclasifica la prioridad de triage generando un UidTriage único.
    /// Si es Rojo, activa alerta roja y asigna automáticamente a Reanimación.
    /// </summary>
    [HttpPost("clasificar")]
    [Authorize(Policy = PoliticasSeguridad.PersonalClinico)]
    public async Task<IActionResult> ClasificarPrioridad(
        [FromBody] ClasificarPrioridadCommand command,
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
    /// CU09: Asigna el paciente a un consultorio disponible según gravedad y saturación.
    /// </summary>
    [HttpPost("asignar-consultorio")]
    public async Task<IActionResult> AsignarConsultorio(
        [FromBody] AsignarPacienteAConsultorioCommand command,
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
    /// CU10: Consulta el tablero de espera ordenado por prioridad y tiempo de espera (filtrable por estado).
    /// Protegido con caché de salida corta (3s) para soportar alta demanda.
    /// </summary>
    [HttpGet("tablero")]
    [OutputCache(PolicyName = PoliticaCacheTablero.Nombre)]
    public async Task<IActionResult> ConsultarTablero(
        [FromQuery] EstadoIngresoUrgencias? estado,
        CancellationToken cancellationToken)
    {
        var resultado = await _sender.Send(new ConsultarTableroEsperaQuery(estado), cancellationToken);
        return Ok(resultado.Valor);
    }

    private IActionResult MapearErrorDeNegocio(string? codigo, string? mensaje)
    {
        var error = RespuestaErrorContrato.Unico(
            codigo ?? "ERROR_TRIAGE",
            mensaje ?? "No se pudo completar la operación de triage.");

        return codigo switch
        {
            "FOLIO_NO_ENCONTRADO" => NotFound(error),
            "INGRESO_NO_ACTIVO" or "CONSULTORIO_SATURADO" or "TODOS_LOS_CONSULTORIOS_SATURADOS" => Conflict(error),
            _ => UnprocessableEntity(error)
        };
    }
}
