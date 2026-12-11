using Urgencias.Domain.Enums;

namespace Urgencias.Application.ModulosExternos.Contratos;

/// <summary>
/// POST /api/v1/solicitudes de Banco de Sangre (v0.3.0). Un componente por solicitud, sin grupo ni Rh.
/// UidSolicitudOrigen se genera una vez y se reutiliza al reintentar (mismo UID = 200 con el mismo folio).
/// </summary>
public sealed record SolicitudSangre(
    Guid UidSolicitudOrigen,
    Guid UidPaciente,
    ComponenteSanguineo Componente,
    int Cantidad,
    PrioridadSangre Prioridad,
    Guid UidTriage);

/// <summary>
/// POST /api/v1/solicitudes/{folio}/adicionales con un uidSolicitudOrigen nuevo.
/// Banco de Sangre exige uidSolicitudOrigen, componente, cantidad y prioridad.
/// </summary>
public sealed record AdicionalSangre(
    Guid UidSolicitudOrigen,
    int Cantidad,
    ComponenteSanguineo? Componente = null,
    PrioridadSangre? Prioridad = null);

/// <summary>Lo que devuelve Banco al crear la solicitud o al pedir adicionales.</summary>
public sealed record AcuseSolicitudSangre(
    string Folio,
    string Estado);

/// <summary>
/// GET /api/v1/solicitudes/{folio}. Estados: recibida, en_revision, requiere_correccion,
/// en_atencion, entregada, rechazada, cancelada.
/// Suposición: Entregadas viene cuando Banco informa unidades; si no lo informa queda en null.
/// Las fechas de Banco llegan en UTC con Z y aquí ya vienen convertidas a hora local sin zona.
/// </summary>
public sealed record EstadoSolicitudSangreDto(
    string Folio,
    string Estado,
    int? Entregadas,
    string? Motivo,
    DateTime? FechaActualizacion);
