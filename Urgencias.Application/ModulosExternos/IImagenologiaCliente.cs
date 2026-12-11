using Urgencias.Application.ModulosExternos.Contratos;

namespace Urgencias.Application.ModulosExternos;

/// <summary>
/// Imagenología (CU22), contrato confirmado el 10 dic 2026.
/// Si Imagenología rechaza los datos lanza HttpRequestException con el código 4xx.
/// Si no responde (red, timeout o 5xx) lanza HttpRequestException, TimeoutException o TaskCanceledException.
/// </summary>
public interface IImagenologiaCliente : IModuloExterno
{
    Task<AcuseSolicitudEstudio> CrearSolicitudAsync(
        SolicitudEstudioImagen solicitud,
        CancellationToken cancellationToken = default);

    /// <summary>Devuelve null si Imagenología no conoce el folio (404).</summary>
    Task<EstadoEstudioImagenDto?> ConsultarSolicitudAsync(
        string folioSolicitud,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<EstudioCatalogoDto>> ObtenerCatalogoAsync(
        CancellationToken cancellationToken = default);
}
