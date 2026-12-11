namespace Urgencias.Application.ModulosExternos;

/// <summary>Aviso de Almacén de que un insumo crítico de Urgencias está bajo o agotado.</summary>
public sealed record AlertaInsumoDto(
    string AlertaId,
    string Insumo,
    string? Disponibilidad,
    DateTime? FechaDeteccion);

/// <summary>
/// Alertas de insumos de Almacén (equipo 6), rutas confirmadas el 10 dic:
/// - GET  /api/alertas-insumos?moduloDestino=URG&amp;estado=PENDIENTE  ([] si no hay avisos)
/// - POST /api/alertas-insumos/{id}/acuse  {"personalUuid": "..."} → 204.
///   Va con el JWT de la persona que confirma (rol URG_ENFERMERO, modulo URG) y su mismo personalUuid.
/// </summary>
public interface IAlmacenAlertasCliente
{
    Task<IReadOnlyList<AlertaInsumoDto>> ListarAlertasPendientesAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Lanza HttpRequestException con StatusCode 401/403 si Almacén no acepta el token de la persona,
    /// 4xx si rechaza el acuse, o una excepción transitoria si no responde.
    /// </summary>
    Task AcusarAlertaAsync(
        string alertaId,
        Guid personalUuid,
        string? tokenUsuario,
        CancellationToken cancellationToken = default);
}
