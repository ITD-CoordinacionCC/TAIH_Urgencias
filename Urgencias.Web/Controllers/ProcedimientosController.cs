using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Urgencias.Application.CasosUso.Procedimientos.RegistrarProcedimiento;
using Urgencias.Web.Comun;
using Urgencias.Web.Seguridad;

namespace Urgencias.Web.Controllers;

/// <summary>
/// Endpoints de Procedimientos médicos (CU17).
/// </summary>
[ApiController]
[Route("api/procedimientos")]
public sealed class ProcedimientosController : ControllerBase
{
    private readonly ISender _sender;

    public ProcedimientosController(ISender sender)
    {
        _sender = sender;
    }

    /// <summary>
    /// CU17: Registra un procedimiento (curación, sutura, canalización, sondaje, etc.).
    /// </summary>
    [HttpPost]
    [Authorize(Policy = PoliticasSeguridad.PersonalClinico)]
    public async Task<IActionResult> RegistrarProcedimiento(
        [FromBody] RegistrarProcedimientoCommand command,
        CancellationToken cancellationToken)
    {
        var resultado = await _sender.Send(command, cancellationToken);

        if (!resultado.Exito)
        {
            return MapearErrorDeNegocio(resultado.CodigoError, resultado.MensajeError);
        }

        return Created(string.Empty, resultado.Valor);
    }

    private IActionResult MapearErrorDeNegocio(string? codigo, string? mensaje)
    {
        var error = RespuestaErrorContrato.Unico(
            codigo ?? "ERROR_PROCEDIMIENTO",
            mensaje ?? "No se pudo registrar el procedimiento.");

        return codigo switch
        {
            "FOLIO_NO_ENCONTRADO" => NotFound(error),
            "INGRESO_NO_ACTIVO" or "VALORACION_NO_INICIADA" => Conflict(error),
            _ => UnprocessableEntity(error)
        };
    }
}
