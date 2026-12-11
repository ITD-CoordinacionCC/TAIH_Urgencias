using MediatR;
using Microsoft.AspNetCore.Authorization;
using System.Globalization;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Urgencias.Application.CasosUso.Referencias.GestionarReferencias;
using Urgencias.Application.CasosUso.Referencias.RecibirReferenciaExterna;
using Urgencias.Web.Comun;
using Urgencias.Web.Seguridad;

namespace Urgencias.Web.Controllers;

/// <summary>
/// Endpoints externos expuestos por Urgencias para Consulta Externa (CU30).
/// Cumple CONTRATO-HOSPITAL.md:
/// - POST /api/externa/v1/referencias: acepta rol SERVICIO + modulo CE; 201 nueva, 200 si ya existía (idempotente).
/// - GET  /api/externa/v1/referencias/{folio}: consulta estado (SOLICITADA, RECIBIDA, RECHAZADA).
/// </summary>
[ApiController]
[Route("api/externa/v1/referencias")]
public sealed class ReferenciasExternasController : ControllerBase
{
    private readonly ISender _sender;

    public ReferenciasExternasController(ISender sender)
    {
        _sender = sender;
    }

    /// <summary>
    /// CU30: Recibe una referencia enviada por Consulta Externa (módulo CE, rol SERVICIO).
    /// No ingresa automáticamente al paciente: lo deja en la bandeja de Recepción.
    /// </summary>
    [HttpPost]
    [Authorize(Policy = PoliticasSeguridad.ConsultaExternaServicio)]
    public async Task<IActionResult> RecibirReferencia(
        [FromBody] JsonElement cuerpoSolicitud,
        CancellationToken cancellationToken)
    {
        // Acordado con Consulta Externa: sobre data.attributes y diagnostico como objeto { codigoCie10, descripcion }.
        var command = LectorReferenciaExterna.Leer(cuerpoSolicitud);
        var resultado = await _sender.Send(command, cancellationToken);
        var valor = resultado.Valor!;

        var cuerpo = new
        {
            data = new
            {
                type = "referencia",
                id = valor.FolioSolicitud,
                attributes = new
                {
                    folioSolicitud = valor.FolioSolicitud,
                    estado = valor.Estado,
                    fechaSolicitud = valor.Fecha.ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture)
                }
            }
        };

        // Mismo moduloOrigen y folioReferencia -> 200 OK con el folio existente; nueva -> 201 Created.
        return valor.EsNueva
            ? Created($"/api/externa/v1/referencias/{valor.FolioSolicitud}", cuerpo)
            : Ok(cuerpo);
    }

    /// <summary>
    /// CU30: Consulta el estado actual de una referencia por folioSolicitud (URG-REF-...).
    /// </summary>
    [HttpGet("{folio}")]
    [Authorize(Policy = PoliticasSeguridad.ConsultaReferenciaExterna)]
    public async Task<IActionResult> ConsultarReferencia(
        [FromRoute] string folio,
        CancellationToken cancellationToken)
    {
        var resultado = await _sender.Send(new ConsultarReferenciaExternaQuery(folio), cancellationToken);

        if (!resultado.Exito)
        {
            return NotFound(RespuestaErrorContrato.Unico(
                resultado.CodigoError ?? "REFERENCIA_NO_ENCONTRADA",
                resultado.MensajeError ?? "Referencia no encontrada."));
        }

        // Mismo sobre del contrato que el POST.
        return Ok(new { data = new { type = "referencia", id = folio, attributes = resultado.Valor } });
    }
}
