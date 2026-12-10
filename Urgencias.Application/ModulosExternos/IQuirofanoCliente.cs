using Urgencias.Application.ModulosExternos.Contratos;

namespace Urgencias.Application.ModulosExternos;

/// <summary>
/// Contrato hacia Quirófano (equipo 8), CU24.
/// Quirófano no manda avisos: Urgencias consulta el estado con el folio cuando lo necesita.
/// No existe endpoint para cancelar (se avisa al jefe de quirófano).
/// </summary>
public interface IQuirofanoCliente
{
    Task<IReadOnlyList<ProcedimientoQuirurgicoDto>> ObtenerProcedimientosAsync(
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Envía la solicitud. Lanza HttpRequestException con StatusCode 4xx si Quirófano rechaza los datos,
    /// o una excepción transitoria (timeout, red, 5xx) si no responde.
    /// </summary>
    Task<AcuseSolicitudCirugia> EnviarSolicitudCirugiaAsync(
        SolicitudCirugia solicitud,
        CancellationToken cancellationToken = default);

    /// <summary>Devuelve null si Quirófano no conoce ese folio (404).</summary>
    Task<EstadoSolicitudCirugiaDto?> ConsultarSolicitudAsync(
        string folioSolicitud,
        CancellationToken cancellationToken = default);
}
