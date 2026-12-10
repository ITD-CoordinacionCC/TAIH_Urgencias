using MediatR;
using Microsoft.AspNetCore.Mvc;
using Urgencias.Application.CasosUso.Consultorios.ConsultarConsultoriosDisponibles;

namespace Urgencias.Web.Controllers;

/// <summary>
/// Endpoints del subdominio de Consultorios (CU01).
/// Patrón de ejemplo para Queries de MediatR.
/// </summary>
[ApiController]
[Route("api/consultorios")]
public sealed class ConsultoriosController : ControllerBase
{
    private readonly ISender _sender;

    public ConsultoriosController(ISender sender)
    {
        _sender = sender;
    }

    /// <summary>
    /// CU01: Consulta consultorios disponibles y el médico asignado por Trabajo Social.
    /// </summary>
    [HttpGet("disponibles")]
    public async Task<IActionResult> ObtenerDisponibles(
        [FromQuery] string? area,
        CancellationToken cancellationToken)
    {
        var resultado = await _sender.Send(
            new ConsultarConsultoriosDisponiblesQuery(area),
            cancellationToken);

        return Ok(resultado.Valor);
    }
}
