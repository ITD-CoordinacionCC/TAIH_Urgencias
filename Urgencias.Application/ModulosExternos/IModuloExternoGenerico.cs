using Urgencias.Application.ModulosExternos.Contratos;

namespace Urgencias.Application.ModulosExternos;

/// <summary>
/// Versión genérica: cada módulo recibe su propio tipo de solicitud.
/// </summary>
public interface IModuloExterno<in TSolicitud> : IModuloExterno
{
    Task<AcuseSolicitudExterna> EnviarSolicitudAsync(TSolicitud solicitud, CancellationToken cancellationToken = default);
}
