using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Urgencias.Application.CasosUso.Atencion.ConsultarHistorialAtencion;
using Urgencias.Application.CasosUso.Atencion.RegistrarNotaEvolucion;
using Urgencias.Web.Comun;
using Urgencias.Web.Seguridad;

namespace Urgencias.Web.Controllers;

/// <summary>
/// Endpoints de seguimiento de la atención (Persona C): CU27 nota de evolución y CU28 historial.
/// </summary>
[ApiController]
[Route("api/atencion")]
public sealed class AtencionController : ControllerBase
{
    private readonly ISender _sender;

    public AtencionController(ISender sender)
    {
        _sender = sender;
    }

    /// <summary>
    /// CU27: Registra una nota de evolución. Requiere valoración iniciada y nota inicial (CU12).
    /// </summary>
    [HttpPost("notas-evolucion")]
    [Authorize(Policy = PoliticasSeguridad.SoloMedico)]
    public async Task<IActionResult> RegistrarNotaEvolucion(
        [FromBody] RegistrarNotaEvolucionCommand command,
        CancellationToken cancellationToken)
    {
        var resultado = await _sender.Send(command, cancellationToken);

        if (!resultado.Exito)
        {
            return MapearError(resultado.CodigoError, resultado.MensajeError);
        }

        return Created(string.Empty, resultado.Valor);
    }

    /// <summary>
    /// CU28: Historial de atención del folio como línea de tiempo (también para folios egresados).
    /// </summary>
    [HttpGet("historial/{folio}")]
    [Authorize(Policy = PoliticasSeguridad.PersonalClinico)]
    public async Task<IActionResult> ConsultarHistorial(string folio, CancellationToken cancellationToken)
    {
        var resultado = await _sender.Send(new ConsultarHistorialAtencionQuery(folio), cancellationToken);

        if (!resultado.Exito)
        {
            return MapearError(resultado.CodigoError, resultado.MensajeError);
        }

        return Ok(resultado.Valor);
    }

    private IActionResult MapearError(string? codigo, string? mensaje)
    {
        var error = RespuestaErrorContrato.Unico(
            codigo ?? "ERROR_ATENCION",
            mensaje ?? "No se pudo completar la operación.");

        return codigo switch
        {
            "FOLIO_NO_ENCONTRADO" => NotFound(error),
            "INGRESO_NO_ACTIVO" or "VALORACION_NO_INICIADA" or "NOTA_INICIAL_REQUERIDA" => Conflict(error),
            _ => UnprocessableEntity(error)
        };
    }
}
