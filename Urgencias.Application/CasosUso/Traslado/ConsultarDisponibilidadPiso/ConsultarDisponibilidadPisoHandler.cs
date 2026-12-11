using MediatR;
using Urgencias.Application.Comun;
using Urgencias.Application.ModulosExternos;
using Urgencias.Application.ModulosExternos.Contratos;

namespace Urgencias.Application.CasosUso.Traslado.ConsultarDisponibilidadPiso;

public sealed class ConsultarDisponibilidadPisoHandler
    : IRequestHandler<ConsultarDisponibilidadPisoQuery, Resultado<DisponibilidadPisoDto>>
{
    private readonly IPisoHospitalarioCliente _pisoCliente;

    public ConsultarDisponibilidadPisoHandler(IPisoHospitalarioCliente pisoCliente)
    {
        _pisoCliente = pisoCliente;
    }

    public async Task<Resultado<DisponibilidadPisoDto>> Handle(
        ConsultarDisponibilidadPisoQuery request,
        CancellationToken cancellationToken)
    {
        try
        {
            var lista = await _pisoCliente.ObtenerDisponibilidadAsync(cancellationToken);
            return Resultado<DisponibilidadPisoDto>.Ok(lista);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested &&
                                   ex is HttpRequestException or TimeoutException or TaskCanceledException)
        {
            return Resultado<DisponibilidadPisoDto>.Fallo(
                "PISO_NO_DISPONIBLE",
                "No se pudo consultar la disponibilidad de Piso Hospitalario en este momento.");
        }
    }
}
