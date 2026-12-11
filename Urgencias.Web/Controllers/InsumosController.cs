using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Urgencias.Application.CasosUso.Insumos.ActualizarSeguimientoInsumos;
using Urgencias.Application.CasosUso.Insumos.ConfirmarRecepcionInsumos;
using Urgencias.Application.CasosUso.Insumos.ConsultarCatalogoInsumos;
using Urgencias.Application.CasosUso.Insumos.SolicitarInsumos;
using Urgencias.Web.Comun;
using Urgencias.Web.Seguridad;

namespace Urgencias.Web.Controllers;

/// <summary>
/// Endpoints de insumos con Almacén (CU21).
/// </summary>
[ApiController]
[Route("api/insumos")]
public sealed class InsumosController : ControllerBase
{
    private readonly ISender _sender;

    public InsumosController(ISender sender)
    {
        _sender = sender;
    }

    /// <summary>
    /// Apoyo de CU21: lista fija de insumos de Almacén.
    /// </summary>
    [HttpGet("catalogo")]
    [Authorize(Policy = PoliticasSeguridad.PersonalClinico)]
    public async Task<IActionResult> ConsultarCatalogo(CancellationToken cancellationToken)
    {
        var resultado = await _sender.Send(new ConsultarCatalogoInsumosQuery(), cancellationToken);

        if (!resultado.Exito)
        {
            return MapearErrorDeNegocio(resultado.CodigoError, resultado.MensajeError);
        }

        return Ok(resultado.Valor);
    }

    /// <summary>
    /// CU21: Solicita insumos a Almacén. 201 si lo recibió,
    /// 202 si no respondió y quedó pendiente (reintentar con el mismo borradorId).
    /// </summary>
    [HttpPost("requisiciones")]
    [Authorize(Policy = PoliticasSeguridad.PersonalClinico)]
    public async Task<IActionResult> Solicitar(
        [FromBody] SolicitarInsumosCommand command,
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
    /// CU21: Pregunta a Almacén el seguimiento (estado, cantidades y folios de salida) y lo guarda.
    /// </summary>
    [HttpPost("requisiciones/seguimiento")]
    [Authorize(Policy = PoliticasSeguridad.PersonalClinico)]
    public async Task<IActionResult> ActualizarSeguimiento(
        [FromBody] ActualizarSeguimientoInsumosCommand command,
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
    /// CU21: Confirma la recepción de una salida de Almacén. 201 si Almacén recibió el acuse,
    /// 202 si la recepción quedó guardada pero el acuse está pendiente.
    /// </summary>
    [HttpPost("requisiciones/recepcion")]
    [Authorize(Policy = PoliticasSeguridad.PersonalClinico)]
    public async Task<IActionResult> ConfirmarRecepcion(
        [FromBody] ConfirmarRecepcionInsumosCommand command,
        CancellationToken cancellationToken)
    {
        var resultado = await _sender.Send(command, cancellationToken);

        if (!resultado.Exito)
        {
            return MapearErrorDeNegocio(resultado.CodigoError, resultado.MensajeError);
        }

        if (resultado.Valor!.AcusePendiente)
        {
            return Accepted(resultado.Valor);
        }

        return Created(string.Empty, resultado.Valor);
    }

    private IActionResult MapearErrorDeNegocio(string? codigo, string? mensaje)
    {
        var error = RespuestaErrorContrato.Unico(
            codigo ?? "ERROR_ALMACEN",
            mensaje ?? "No se pudo completar la operación con Almacén.");

        return codigo switch
        {
            "FOLIO_NO_ENCONTRADO" or "REQUISICION_NO_ENCONTRADA" or "COMPROBANTE_NO_ENCONTRADO" => NotFound(error),
            "INGRESO_NO_ACTIVO" or "RECEPCION_YA_REGISTRADA" => Conflict(error),
            "ALMACEN_NO_DISPONIBLE" => StatusCode(StatusCodes.Status503ServiceUnavailable, error),
            _ => UnprocessableEntity(error)
        };
    }
}
