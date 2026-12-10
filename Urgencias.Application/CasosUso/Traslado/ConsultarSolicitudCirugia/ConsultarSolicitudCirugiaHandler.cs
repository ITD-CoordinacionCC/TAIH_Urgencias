using MediatR;
using Urgencias.Application.Comun;
using Urgencias.Application.ModulosExternos;
using Urgencias.Application.ModulosExternos.Contratos;

namespace Urgencias.Application.CasosUso.Traslado.ConsultarSolicitudCirugia;

public sealed class ConsultarSolicitudCirugiaHandler
    : IRequestHandler<ConsultarSolicitudCirugiaQuery, Resultado<EstadoSolicitudCirugiaDto>>
{
    private readonly IQuirofanoCliente _quirofanoCliente;

    public ConsultarSolicitudCirugiaHandler(IQuirofanoCliente quirofanoCliente)
    {
        _quirofanoCliente = quirofanoCliente;
    }

    public async Task<Resultado<EstadoSolicitudCirugiaDto>> Handle(
        ConsultarSolicitudCirugiaQuery request,
        CancellationToken cancellationToken)
    {
        var folio = request.FolioSolicitud.Trim();

        try
        {
            var estado = await _quirofanoCliente.ConsultarSolicitudAsync(folio, cancellationToken);

            return estado is null
                ? Resultado<EstadoSolicitudCirugiaDto>.Fallo(
                    "SOLICITUD_QUIROFANO_NO_ENCONTRADA",
                    $"Quirófano no tiene una solicitud con el folio '{folio}'.")
                : Resultado<EstadoSolicitudCirugiaDto>.Ok(estado);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested &&
                                   ex is HttpRequestException or TimeoutException or TaskCanceledException)
        {
            // CONTRATO-HOSPITAL: en una consulta que falla, el dato se muestra como "no disponible".
            return Resultado<EstadoSolicitudCirugiaDto>.Fallo(
                "QUIROFANO_NO_DISPONIBLE",
                "Quirófano no está disponible en este momento. Intenta consultar más tarde.");
        }
    }
}
