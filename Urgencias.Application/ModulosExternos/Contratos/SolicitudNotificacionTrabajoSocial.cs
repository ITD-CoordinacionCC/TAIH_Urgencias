using Urgencias.Domain.Enums;

namespace Urgencias.Application.ModulosExternos.Contratos;

/// <summary>
/// Informe que Urgencias envía a Trabajo Social (CU06) ante rechazos, pacientes sin identificar,
/// sin responsable, vulnerables, defunciones o casos médico-legales.
/// [Suposición]: Estructura propuesta mientras Trabajo Social (equipo 4) publica su API.
/// </summary>
public sealed record SolicitudNotificacionTrabajoSocial(
    TipoNotificacionTrabajoSocial Tipo,
    Guid? PacienteUuid,
    string? FolioIngreso,
    string Motivo,
    bool RequiereAvisoMinisterioPublico,
    string EnviadoPor);

public sealed record AcuseNotificacionTrabajoSocial(
    string FolioNotificacion,
    DateTimeOffset FechaRecepcionUtc);
