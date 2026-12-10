using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Urgencias.Application.CasosUso.Estabilizacion.RegistrarManiobraEstabilizacion;
using Urgencias.Web.Comun;
using Urgencias.Web.Seguridad;

namespace Urgencias.Web.Controllers;

/// <summary>
/// Endpoints de Estabilización del paciente (CU14).
/// </summary>
[ApiController]
[Route("api/estabilizacion")]
public sealed class EstabilizacionController : ControllerBase
{
    private readonly ISender _sender;

    public EstabilizacionController(ISender sender)
    {
        _sender = sender;
    }

    /// <summary>
    /// CU14: Registra una maniobra de estabilización (RCP, vía aérea, hemorragia, etc.)
    /// y, si aplica, el Código Infarto o Código Mater activado.
    /// </summary>
    [HttpPost("maniobras")]
    [Authorize(Policy = PoliticasSeguridad.PersonalClinico)]
    public async Task<IActionResult> RegistrarManiobra(
        [FromBody] RegistrarManiobraEstabilizacionCommand command,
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
            codigo ?? "ERROR_ESTABILIZACION",
            mensaje ?? "No se pudo registrar la maniobra de estabilización.");

        return codigo switch
        {
            "FOLIO_NO_ENCONTRADO" => NotFound(error),
            "INGRESO_NO_ACTIVO" => Conflict(error),
            _ => UnprocessableEntity(error)
        };
    }
}
