using MediatR;
using Urgencias.Application.Comun;
using Urgencias.Application.ModulosExternos;
using Urgencias.Application.ModulosExternos.Contratos;

namespace Urgencias.Application.CasosUso.Imagenologia.ConsultarCatalogoEstudios;

public sealed class ConsultarCatalogoEstudiosHandler
    : IRequestHandler<ConsultarCatalogoEstudiosQuery, Resultado<IReadOnlyList<EstudioCatalogoDto>>>
{
    private readonly IImagenologiaCliente _imagenologia;

    public ConsultarCatalogoEstudiosHandler(IImagenologiaCliente imagenologia)
    {
        _imagenologia = imagenologia;
    }

    public async Task<Resultado<IReadOnlyList<EstudioCatalogoDto>>> Handle(
        ConsultarCatalogoEstudiosQuery request,
        CancellationToken cancellationToken)
    {
        try
        {
            var catalogo = await _imagenologia.ObtenerCatalogoAsync(cancellationToken);
            return Resultado<IReadOnlyList<EstudioCatalogoDto>>.Ok(catalogo);
        }
        catch (Exception ex) when (FallosModuloExterno.EsFalloTransitorio(ex, cancellationToken))
        {
            return Resultado<IReadOnlyList<EstudioCatalogoDto>>.Fallo(
                "IMAGENOLOGIA_NO_DISPONIBLE",
                "Imagenología no respondió. Intenta más tarde.");
        }
    }
}
