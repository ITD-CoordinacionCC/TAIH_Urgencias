using MediatR;
using Urgencias.Application.Comun;
using Urgencias.Application.ModulosExternos;
using Urgencias.Application.ModulosExternos.Contratos;

namespace Urgencias.Application.CasosUso.Traslado.ConsultarSolicitudPiso;

public sealed class ConsultarSolicitudPisoHandler
    : IRequestHandler<ConsultarSolicitudPisoQuery, Resultado<EstadoSolicitudIngresoPisoDto>>
{
    private readonly IPisoHospitalarioCliente _pisoCliente;

    public ConsultarSolicitudPisoHandler(IPisoHospitalarioCliente pisoCliente)
    {
        _pisoCliente = pisoCliente;
    }

    public async Task<Resultado<EstadoSolicitudIngresoPisoDto>> Handle(
        ConsultarSolicitudPisoQuery request,
        CancellationToken cancellationToken)
    {
        var folio = request.FolioSolicitud.Trim();

        try
        {
            var estado = await _pisoCliente.ConsultarSolicitudAsync(folio, cancellationToken);

            return estado is null
                ? Resultado<EstadoSolicitudIngresoPisoDto>.Fallo(
                    "SOLICITUD_PISO_NO_ENCONTRADA",
                    $"Piso Hospitalario no tiene una solicitud con el folio '{folio}'.")
                : Resultado<EstadoSolicitudIngresoPisoDto>.Ok(estado);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested &&
                                   ex is HttpRequestException or TimeoutException or TaskCanceledException)
        {
            return Resultado<EstadoSolicitudIngresoPisoDto>.Fallo(
                "PISO_NO_DISPONIBLE",
                "Piso Hospitalario no está disponible en este momento. Intenta consultar más tarde.");
        }
    }
}
