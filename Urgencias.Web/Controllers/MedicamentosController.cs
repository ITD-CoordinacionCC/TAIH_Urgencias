using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Urgencias.Application.CasosUso.Medicamentos.RegistrarAdministracionMedicamento;
using Urgencias.Web.Comun;
using Urgencias.Web.Seguridad;

namespace Urgencias.Web.Controllers;

/// <summary>
/// Endpoints de medicamentos en Urgencias (CU20).
/// </summary>
[ApiController]
[Route("api/medicamentos")]
public sealed class MedicamentosController : ControllerBase
{
    private readonly ISender _sender;

    public MedicamentosController(ISender sender)
    {
        _sender = sender;
    }

    /// <summary>
    /// CU20: Registra un medicamento administrado al paciente (medicamento, dosis, vía y hora).
    /// </summary>
    [HttpPost("administraciones")]
    [Authorize(Policy = PoliticasSeguridad.SoloEnfermeria)]
    public async Task<IActionResult> RegistrarAdministracion(
        [FromBody] RegistrarAdministracionMedicamentoCommand command,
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
            codigo ?? "ERROR_MEDICAMENTOS",
            mensaje ?? "No se pudo registrar el medicamento.");

        return codigo switch
        {
            "FOLIO_NO_ENCONTRADO" => NotFound(error),
            "INGRESO_NO_ACTIVO" => Conflict(error),
            _ => UnprocessableEntity(error)
        };
    }
}
