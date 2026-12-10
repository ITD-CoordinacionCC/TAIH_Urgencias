using System.Text.Json.Serialization;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Urgencias.Application.CasosUso.Recepcion.NotificarTrabajoSocial;
using Urgencias.Application.CasosUso.Recepcion.RegistrarIngresoUrgencias;
using Urgencias.Application.CasosUso.Recepcion.RegistrarPacienteNoIdentificado;
using Urgencias.Application.CasosUso.Recepcion.ValidarDerechohabiencia;
using Urgencias.Application.CasosUso.Recepcion.VincularPacienteNoIdentificado;
using Urgencias.Application.CasosUso.Referencias.GestionarReferencias;
using Urgencias.Domain.Enums;
using Urgencias.Web.Comun;
using Urgencias.Web.Seguridad;

namespace Urgencias.Web.Controllers;

/// <summary>
/// Endpoints del subdominio de Recepción (CU02 a CU06 y bandeja de referencias CU30).
/// </summary>
[ApiController]
[Route("api/recepcion")]
public sealed class RecepcionController : ControllerBase
{
    private readonly ISender _sender;

    public RecepcionController(ISender sender)
    {
        _sender = sender;
    }

    /// <summary>
    /// CU02: Valida la derechohabiencia por UUID ante Trabajo Social, guarda el resultado
    /// (incluyendo rechazos) y dispara CU06 si el derecho está Vencido o No registrado.
    /// </summary>
    [HttpPost("derechohabiencia/validar")]
    [Authorize(Policy = PoliticasSeguridad.SoloRecepcionista)]
    public async Task<IActionResult> ValidarDerechohabiencia(
        [FromBody] ValidarDerechohabienciaCommand command,
        CancellationToken cancellationToken)
    {
        var resultado = await _sender.Send(command, cancellationToken);

        if (!resultado.Exito)
        {
            return UnprocessableEntity(new
            {
                errors = new[]
                {
                    new ErrorContratoItem(
                        resultado.CodigoError ?? "DERECHOHABIENCIA_RECHAZADA",
                        resultado.MensajeError ?? "Derechohabiencia no vigente.")
                },
                detalle = resultado.Valor
            });
        }

        return Ok(resultado.Valor);
    }

    /// <summary>
    /// CU03: Registra el ingreso de un paciente identificado a Urgencias.
    /// Requiere CU02 Vigente, existencia en Expediente Clínico y no tener ingreso activo duplicado.
    /// </summary>
    [HttpPost("ingresos")]
    [Authorize(Policy = PoliticasSeguridad.SoloRecepcionista)]
    public async Task<IActionResult> RegistrarIngreso(
        [FromBody] RegistrarIngresoUrgenciasCommand command,
        CancellationToken cancellationToken)
    {
        var resultado = await _sender.Send(command, cancellationToken);

        if (!resultado.Exito)
        {
            var error = RespuestaErrorContrato.Unico(
                resultado.CodigoError ?? "ERROR_INGRESO",
                resultado.MensajeError ?? "No se pudo registrar el ingreso.");

            return resultado.CodigoError switch
            {
                "INGRESO_ACTIVO_DUPLICADO" => Conflict(error),
                _ => UnprocessableEntity(error)
            };
        }

        return Created($"/api/recepcion/ingresos/{resultado.Valor!.Folio}", resultado.Valor);
    }

    /// <summary>
    /// CU04: Registra un paciente no identificado con folio URG-PROV-... y UUID provisional, y notifica a Trabajo Social (CU06).
    /// </summary>
    [HttpPost("ingresos/no-identificado")]
    public async Task<IActionResult> RegistrarPacienteNoIdentificado(
        [FromBody] RegistrarPacienteNoIdentificadoCommand command,
        CancellationToken cancellationToken)
    {
        var resultado = await _sender.Send(command, cancellationToken);
        return Created($"/api/recepcion/ingresos/{resultado.Valor!.FolioProvisional}", resultado.Valor);
    }

    /// <summary>
    /// CU05: Vincula un folio provisional (CU04) con el UUID real en Expediente Clínico y dispara CU02.
    /// </summary>
    [HttpPut("ingresos/{folioProvisional}/vincular")]
    [Authorize(Policy = PoliticasSeguridad.SoloRecepcionista)]
    public async Task<IActionResult> VincularPacienteNoIdentificado(
        [FromRoute] string folioProvisional,
        [FromBody] VincularPacienteBody body,
        CancellationToken cancellationToken)
    {
        var command = new VincularPacienteNoIdentificadoCommand(
            folioProvisional,
            body.PacienteUuidReal,
            body.TipoDerechohabiente,
            body.ResponsableNombre,
            body.ResponsableTelefono,
            body.ResponsableParentesco);

        var resultado = await _sender.Send(command, cancellationToken);

        if (!resultado.Exito)
        {
            var error = RespuestaErrorContrato.Unico(
                resultado.CodigoError ?? "ERROR_VINCULACION",
                resultado.MensajeError ?? "No se pudo vincular el folio provisional.");

            return resultado.CodigoError switch
            {
                "FOLIO_NO_ENCONTRADO" => NotFound(error),
                "INGRESO_ACTIVO_DUPLICADO" or "INGRESO_YA_VINCULADO" or "INGRESO_NO_ACTIVO" => Conflict(error),
                _ => UnprocessableEntity(error)
            };
        }

        return Ok(resultado.Valor);
    }

    /// <summary>
    /// CU06: Envía una notificación formal a Trabajo Social y guarda el registro en solicitudes_externas y colección local.
    /// </summary>
    [HttpPost("notificaciones-trabajo-social")]
    public async Task<IActionResult> NotificarTrabajoSocial(
        [FromBody] NotificarTrabajoSocialCommand command,
        CancellationToken cancellationToken)
    {
        var resultado = await _sender.Send(command, cancellationToken);
        return Created(string.Empty, resultado.Valor);
    }

    /// <summary>
    /// Bandeja de referencias entrantes desde Consulta Externa (CU30) para la pantalla de Persona C.
    /// </summary>
    [HttpGet("referencias")]
    public async Task<IActionResult> ListarBandejaReferencias(
        [FromQuery] EstadoReferenciaExterna? estado,
        CancellationToken cancellationToken)
    {
        var resultado = await _sender.Send(new ListarBandejaReferenciasQuery(estado), cancellationToken);
        return Ok(resultado.Valor);
    }

    /// <summary>
    /// Permite a Recepción actualizar una referencia de la bandeja a RECIBIDA o RECHAZADA tras CU02/CU03.
    /// </summary>
    [HttpPatch("referencias/{folio}/estado")]
    [Authorize(Policy = PoliticasSeguridad.SoloRecepcionista)]
    public async Task<IActionResult> ActualizarEstadoReferencia(
        [FromRoute] string folio,
        [FromBody] ActualizarEstadoReferenciaBody body,
        CancellationToken cancellationToken)
    {
        var resultado = await _sender.Send(
            new ActualizarEstadoReferenciaCommand(folio, body.NuevoEstado, body.FolioIngresoAsociado, body.Observaciones),
            cancellationToken);

        if (!resultado.Exito)
        {
            return NotFound(RespuestaErrorContrato.Unico(
                resultado.CodigoError ?? "REFERENCIA_NO_ENCONTRADA",
                resultado.MensajeError ?? "Referencia no encontrada."));
        }

        return Ok(resultado.Valor);
    }

    public sealed record VincularPacienteBody(
        [property: JsonRequired] Guid PacienteUuidReal,
        [property: JsonRequired] TipoDerechohabiente TipoDerechohabiente,
        string? ResponsableNombre = null,
        string? ResponsableTelefono = null,
        string? ResponsableParentesco = null);

    public sealed record ActualizarEstadoReferenciaBody(
        [property: JsonRequired] EstadoReferenciaExterna NuevoEstado,
        string? FolioIngresoAsociado = null,
        string? Observaciones = null);
}
