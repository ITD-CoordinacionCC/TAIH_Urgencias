using MediatR;
using Urgencias.Application.Comun;
using Urgencias.Application.ModulosExternos;
using Urgencias.Application.ModulosExternos.Contratos;

namespace Urgencias.Application.CasosUso.Traslado.ConsultarProcedimientosQuirofano;

public sealed class ConsultarProcedimientosQuirofanoHandler
    : IRequestHandler<ConsultarProcedimientosQuirofanoQuery, Resultado<IReadOnlyList<ProcedimientoQuirurgicoDto>>>
{
    private readonly IQuirofanoCliente _quirofanoCliente;

    public ConsultarProcedimientosQuirofanoHandler(IQuirofanoCliente quirofanoCliente)
    {
        _quirofanoCliente = quirofanoCliente;
    }

    public async Task<Resultado<IReadOnlyList<ProcedimientoQuirurgicoDto>>> Handle(
        ConsultarProcedimientosQuirofanoQuery request,
        CancellationToken cancellationToken)
    {
        try
        {
            var lista = await _quirofanoCliente.ObtenerProcedimientosAsync(cancellationToken);
            return Resultado<IReadOnlyList<ProcedimientoQuirurgicoDto>>.Ok(lista);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested &&
                                   ex is HttpRequestException or TimeoutException or TaskCanceledException)
        {
            return Resultado<IReadOnlyList<ProcedimientoQuirurgicoDto>>.Fallo(
                "QUIROFANO_NO_DISPONIBLE",
                "No se pudo obtener el catálogo de Quirófano en este momento.");
        }
    }
}
