using MediatR;
using Urgencias.Application.Comun;
using Urgencias.Application.ModulosExternos;
using Urgencias.Application.ModulosExternos.Contratos;

namespace Urgencias.Application.CasosUso.Imagenologia.ConsultarEstudioImagen;

public sealed class ConsultarEstudioImagenHandler
    : IRequestHandler<ConsultarEstudioImagenQuery, Resultado<EstadoEstudioImagenDto>>
{
    private readonly IImagenologiaCliente _imagenologia;

    public ConsultarEstudioImagenHandler(IImagenologiaCliente imagenologia)
    {
        _imagenologia = imagenologia;
    }

    public async Task<Resultado<EstadoEstudioImagenDto>> Handle(
        ConsultarEstudioImagenQuery request,
        CancellationToken cancellationToken)
    {
        var folio = request.FolioSolicitud.Trim();

        try
        {
            var estado = await _imagenologia.ConsultarSolicitudAsync(folio, cancellationToken);

            if (estado is null)
            {
                return Resultado<EstadoEstudioImagenDto>.Fallo(
                    "ESTUDIO_NO_ENCONTRADO",
                    $"Imagenología no reconoce el folio '{folio}'.");
            }

            return Resultado<EstadoEstudioImagenDto>.Ok(estado);
        }
        catch (Exception ex) when (FallosModuloExterno.EsFalloTransitorio(ex, cancellationToken))
        {
            return Resultado<EstadoEstudioImagenDto>.Fallo(
                "IMAGENOLOGIA_NO_DISPONIBLE",
                "Imagenología no respondió. Intenta más tarde.");
        }
    }
}
