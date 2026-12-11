using MediatR;
using Urgencias.Application.Comun;
using Urgencias.Application.ModulosExternos;

namespace Urgencias.Application.CasosUso.Insumos.ConsultarAlertasInsumos;

public sealed class ConsultarAlertasInsumosHandler
    : IRequestHandler<ConsultarAlertasInsumosQuery, Resultado<IReadOnlyList<AlertaInsumoDto>>>
{
    private readonly IAlmacenAlertasCliente _almacen;

    public ConsultarAlertasInsumosHandler(IAlmacenAlertasCliente almacen)
    {
        _almacen = almacen;
    }

    public async Task<Resultado<IReadOnlyList<AlertaInsumoDto>>> Handle(
        ConsultarAlertasInsumosQuery request,
        CancellationToken cancellationToken)
    {
        try
        {
            var alertas = await _almacen.ListarAlertasPendientesAsync(cancellationToken);
            return Resultado<IReadOnlyList<AlertaInsumoDto>>.Ok(
                alertas.OrderByDescending(a => a.FechaDeteccion ?? DateTime.MinValue).ToList());
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested &&
                                   ex is HttpRequestException or TimeoutException or TaskCanceledException)
        {
            return Resultado<IReadOnlyList<AlertaInsumoDto>>.Fallo(
                "ALMACEN_NO_DISPONIBLE",
                "No se pudieron consultar las alertas de Almacén en este momento.");
        }
    }
}
