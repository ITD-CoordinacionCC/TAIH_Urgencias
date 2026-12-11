using Urgencias.Application.ModulosExternos.Contratos;

namespace Urgencias.Application.ModulosExternos;

/// <summary>
/// Almacén (CU21), contrato cerrado. Hoy va simulado: el token depende de Seguridad y no tenemos su URL.
/// Si Almacén rechaza los datos lanza HttpRequestException con el código 4xx.
/// Si no responde (red, timeout o 5xx) lanza HttpRequestException, TimeoutException o TaskCanceledException.
/// </summary>
public interface IAlmacenCliente : IModuloExterno
{
    Task<AcuseSolicitudInsumos> CrearSolicitudAsync(
        SolicitudInsumosAlmacen solicitud,
        CancellationToken cancellationToken = default);

    /// <summary>Devuelve null si Almacén no conoce el folio (404).</summary>
    Task<SeguimientoInsumosDto?> ConsultarSeguimientoAsync(
        string folio,
        CancellationToken cancellationToken = default);

    /// <summary>Acuse de recepción por folio de salida. Devuelve el estado de la requisición (p. ej. RECIBIDA).</summary>
    Task<string> ConfirmarRecepcionAsync(
        string folio,
        AcuseRecepcionInsumos acuse,
        CancellationToken cancellationToken = default);

    /// <summary>Lista fija de insumos que maneja Almacén.</summary>
    Task<IReadOnlyList<InsumoCatalogoDto>> ObtenerCatalogoAsync(
        CancellationToken cancellationToken = default);
}
