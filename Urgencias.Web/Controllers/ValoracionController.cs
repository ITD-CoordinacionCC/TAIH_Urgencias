using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Urgencias.Application.CasosUso.Valoracion.BuscarDiagnosticosCie10;
using Urgencias.Application.CasosUso.Valoracion.IniciarValoracionMedica;
using Urgencias.Application.CasosUso.Valoracion.RegistrarDiagnostico;
using Urgencias.Application.CasosUso.Valoracion.RegistrarNotaInicial;
using Urgencias.Web.Comun;
using Urgencias.Web.Seguridad;

namespace Urgencias.Web.Controllers;

/// <summary>
/// Endpoints de Valoración médica (CU11, CU12 y CU13).
/// </summary>
[ApiController]
[Route("api/valoracion")]
public sealed class ValoracionController : ControllerBase
{
    private readonly ISender _sender;

    public ValoracionController(ISender sender)
    {
        _sender = sender;
    }

    /// <summary>
    /// CU11: Inicia la valoración médica. El ingreso pasa a "En atención" y se devuelven
    /// las alergias, enfermedades crónicas y tipo de sangre de Expediente Clínico.
    /// </summary>
    [HttpPost("iniciar")]
    [Authorize(Policy = PoliticasSeguridad.SoloMedico)]
    public async Task<IActionResult> IniciarValoracion(
        [FromBody] IniciarValoracionMedicaCommand command,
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
    /// CU13: Registra un diagnóstico con código CIE-10: tipo (principal o secundario) y certeza (presuntivo o definitivo).
    /// </summary>
    [HttpPost("diagnosticos")]
    [Authorize(Policy = PoliticasSeguridad.SoloMedico)]
    public async Task<IActionResult> RegistrarDiagnostico(
        [FromBody] RegistrarDiagnosticoCommand command,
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
    /// CU12: Registra la nota inicial de urgencias. Requiere valoración iniciada y el diagnóstico principal (CU13).
    /// </summary>
    [HttpPost("nota-inicial")]
    [Authorize(Policy = PoliticasSeguridad.SoloMedico)]
    public async Task<IActionResult> RegistrarNotaInicial(
        [FromBody] RegistrarNotaInicialCommand command,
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
    /// Apoyo de CU13: busca diagnósticos CIE-10 por inicio de código ("I21") o por texto ("infarto").
    /// </summary>
    [HttpGet("cie10")]
    [Authorize(Policy = PoliticasSeguridad.SoloMedico)]
    public async Task<IActionResult> BuscarCie10(
        [FromQuery] string texto,
        CancellationToken cancellationToken)
    {
        var resultado = await _sender.Send(new BuscarDiagnosticosCie10Query(texto), cancellationToken);
        return Ok(resultado.Valor);
    }

    private IActionResult MapearErrorDeNegocio(string? codigo, string? mensaje)
    {
        var error = RespuestaErrorContrato.Unico(
            codigo ?? "ERROR_VALORACION",
            mensaje ?? "No se pudo completar la operación de valoración.");

        return codigo switch
        {
            "FOLIO_NO_ENCONTRADO" => NotFound(error),
            "INGRESO_NO_ACTIVO" or "TRIAGE_PENDIENTE" or "VALORACION_YA_INICIADA"
                or "VALORACION_NO_INICIADA" or "DIAGNOSTICO_DUPLICADO"
                or "NOTA_INICIAL_YA_REGISTRADA" or "DIAGNOSTICO_REQUERIDO"
                or "DIAGNOSTICO_PRINCIPAL_YA_REGISTRADO" => Conflict(error),
            _ => UnprocessableEntity(error)
        };
    }
}