using Urgencias.Application.Comun;
using Urgencias.Application.Comun.Seguridad;
using Urgencias.Domain.Constantes;

namespace Urgencias.Application.CasosUso.Egreso.ReenviarReporteAtencion;

/// <summary>
/// CU29: Reenviar a Expediente el reporte de un folio egresado cuyo envío quedó pendiente o fue rechazado.
/// Usa la misma ClaveOrigen, así que Expediente no duplica el documento. También lo puede usar
/// un proceso de servicio (rol SERVICIO) para reintentar pendientes.
/// </summary>
[AutorizarRoles(RolesUrgencias.Medico, RolesUrgencias.Servicio)]
public sealed record ReenviarReporteAtencionCommand(string Folio)
    : ICommand<Resultado<ReenviarReporteAtencionResponse>>;

public sealed record ReenviarReporteAtencionResponse(
    string Folio,
    string EstadoEnvio,
    string? FolioDocumentoExpediente,
    string? Aviso);
