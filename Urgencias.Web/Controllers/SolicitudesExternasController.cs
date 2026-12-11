using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Urgencias.Application.CasosUso.SolicitudesExternas.ActualizarEstadoSolicitudes;
using Urgencias.Web.Comun;
using Urgencias.Web.Seguridad;

namespace Urgencias.Web.Controllers;

/// <summary>
/// Estado de las solicitudes que Urgencias mandó a otros módulos (CU23).
/// </summary>
[ApiController]
[Route("api/solicitudes-externas")]
public sealed class SolicitudesExternasController : ControllerBase
{
    private readonly ISender _sender;

    public SolicitudesExternasController(ISender sender)
    {
        _sender = sender;
    }

    /// <summary>
    /// CU23: Consulta a Banco de Sangre, Imagenología, Almacén y Farmacia el estado de lo pedido para el folio
    /// y lo guarda. Si un módulo no responde, regresa el último estado conocido con un aviso.
    /// </summary>
    [HttpPost("{folio}/actualizar")]
    [Authorize(Policy = PoliticasSeguridad.PersonalClinico)]
    public async Task<IActionResult> Actualizar(string folio, CancellationToken cancellationToken)
    {
        var resultado = await _sender.Send(new ActualizarEstadoSolicitudesCommand(folio), cancellationToken);

        if (!resultado.Exito)
        {
            var error = RespuestaErrorContrato.Unico(
                resultado.CodigoError ?? "ERROR_SOLICITUDES_EXTERNAS",
                resultado.MensajeError ?? "No se pudo consultar el estado de las solicitudes.");

            return resultado.CodigoError == "FOLIO_NO_ENCONTRADO"
                ? NotFound(error)
                : UnprocessableEntity(error);
        }

        return Ok(resultado.Valor);
    }
}
