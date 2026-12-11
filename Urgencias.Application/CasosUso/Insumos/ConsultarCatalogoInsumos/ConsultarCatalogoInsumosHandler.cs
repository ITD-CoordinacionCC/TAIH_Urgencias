using MediatR;
using Urgencias.Application.Comun;
using Urgencias.Application.ModulosExternos;
using Urgencias.Application.ModulosExternos.Contratos;

namespace Urgencias.Application.CasosUso.Insumos.ConsultarCatalogoInsumos;

public sealed class ConsultarCatalogoInsumosHandler
    : IRequestHandler<ConsultarCatalogoInsumosQuery, Resultado<IReadOnlyList<InsumoCatalogoDto>>>
{
    private readonly IAlmacenCliente _almacen;

    public ConsultarCatalogoInsumosHandler(IAlmacenCliente almacen)
    {
        _almacen = almacen;
    }

    public async Task<Resultado<IReadOnlyList<InsumoCatalogoDto>>> Handle(
        ConsultarCatalogoInsumosQuery request,
        CancellationToken cancellationToken)
    {
        try
        {
            var catalogo = await _almacen.ObtenerCatalogoAsync(cancellationToken);
            return Resultado<IReadOnlyList<InsumoCatalogoDto>>.Ok(catalogo);
        }
        catch (Exception ex) when (FallosModuloExterno.EsFalloTransitorio(ex, cancellationToken))
        {
            return Resultado<IReadOnlyList<InsumoCatalogoDto>>.Fallo(
                "ALMACEN_NO_DISPONIBLE",
                "No se pudo leer el catálogo de Almacén. Intenta más tarde.");
        }
    }
}
