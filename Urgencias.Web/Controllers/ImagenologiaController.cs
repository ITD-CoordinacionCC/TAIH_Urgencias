using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Urgencias.Application.CasosUso.Imagenologia.ConsultarCatalogoEstudios;
using Urgencias.Application.CasosUso.Imagenologia.ConsultarEstudioImagen;
using Urgencias.Application.CasosUso.Imagenologia.SolicitarEstudioImagen;
using Urgencias.Web.Comun;
using Urgencias.Web.Seguridad;

namespace Urgencias.Web.Controllers;

/// <summary>
/// Endpoints de estudios de Imagenología (CU22).
/// </summary>
[ApiController]
[Route("api/imagenologia")]
public sealed class ImagenologiaController : ControllerBase
{
    private readonly ISender _sender;

    public ImagenologiaController(ISender sender)
    {
        _sender = sender;
    }

    /// <summary>
    /// CU22: Solicita un estudio a Imagenología. 201 si lo recibió,
    /// 202 si no respondió y quedó pendiente (reintentar con la misma claveOrigen).
    /// </summary>
    [HttpPost("solicitudes")]
    [Authorize(Policy = PoliticasSeguridad.SoloMedico)]
    public async Task<IActionResult> Solicitar(
        [FromBody] SolicitarEstudioImagenCommand command,
        CancellationToken cancellationToken)
    {
        var resultado = await _sender.Send(command, cancellationToken);

        if (!resultado.Exito)
        {
            return MapearErrorDeNegocio(resultado.CodigoError, resultado.MensajeError);
        }

        if (resultado.Valor!.Pendiente)
        {
            return Accepted(resultado.Valor);
        }

        return Created(string.Empty, resultado.Valor);
    }

    /// <summary>
    /// CU22: Estado, realización e informe de un estudio por su folio de Imagenología (IMG-...).
    /// </summary>
    [HttpGet("solicitudes/{folioSolicitud}")]
    [Authorize(Policy = PoliticasSeguridad.PersonalClinico)]
    public async Task<IActionResult> Consultar(
        string folioSolicitud,
        CancellationToken cancellationToken)
    {
        var resultado = await _sender.Send(new ConsultarEstudioImagenQuery(folioSolicitud), cancellationToken);

        if (!resultado.Exito)
        {
            return MapearErrorDeNegocio(resultado.CodigoError, resultado.MensajeError);
        }

        return Ok(resultado.Valor);
    }

    /// <summary>
    /// Apoyo de CU22: catálogo activo de estudios.
    /// </summary>
    [HttpGet("catalogo")]
    [Authorize(Policy = PoliticasSeguridad.SoloMedico)]
    public async Task<IActionResult> ConsultarCatalogo(CancellationToken cancellationToken)
    {
        var resultado = await _sender.Send(new ConsultarCatalogoEstudiosQuery(), cancellationToken);

        if (!resultado.Exito)
        {
            return MapearErrorDeNegocio(resultado.CodigoError, resultado.MensajeError);
        }

        return Ok(resultado.Valor);
    }

    private IActionResult MapearErrorDeNegocio(string? codigo, string? mensaje)
    {
        var error = RespuestaErrorContrato.Unico(
            codigo ?? "ERROR_IMAGENOLOGIA",
            mensaje ?? "No se pudo completar la operación con Imagenología.");

        return codigo switch
        {
            "FOLIO_NO_ENCONTRADO" or "ESTUDIO_NO_ENCONTRADO" => NotFound(error),
            "INGRESO_NO_ACTIVO" => Conflict(error),
            "IMAGENOLOGIA_NO_DISPONIBLE" => StatusCode(StatusCodes.Status503ServiceUnavailable, error),
            _ => UnprocessableEntity(error)
        };
    }
}
