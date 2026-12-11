using Urgencias.Application.ModulosExternos.Contratos;

namespace Urgencias.Application.ModulosExternos;

/// <summary>
/// Contrato hacia Piso Hospitalario (equipo 3), CU25.
/// Igual que Quirófano: Piso no manda avisos; Urgencias consulta el estado con el folio.
/// Rutas confirmadas por Piso: /api/camas, /api/reservas-cama y /api/reservas-cama/{folioReserva}.
/// </summary>
public interface IPisoHospitalarioCliente
{
    Task<IReadOnlyList<DisponibilidadPisoDto>> ObtenerDisponibilidadAsync(
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Lanza HttpRequestException con StatusCode 4xx si Piso rechaza los datos,
    /// o una excepción transitoria (timeout, red, 5xx) si no responde.
    /// </summary>
    Task<AcuseSolicitudIngresoPiso> EnviarSolicitudIngresoAsync(
        SolicitudIngresoPiso solicitud,
        CancellationToken cancellationToken = default);

    /// <summary>Devuelve null si Piso no conoce ese folio (404).</summary>
    Task<EstadoSolicitudIngresoPisoDto?> ConsultarSolicitudAsync(
        string folioSolicitud,
        CancellationToken cancellationToken = default);
}
