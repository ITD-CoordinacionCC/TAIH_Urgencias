using Urgencias.Application.Comun;
using Urgencias.Application.Comun.Seguridad;
using Urgencias.Domain.Comun;
using Urgencias.Domain.Constantes;
using Urgencias.Domain.Entidades;
using Urgencias.Domain.Enums;

namespace Urgencias.Application.CasosUso.Sangre.SolicitarSangreEstabilizacion;

/// <summary>
/// CU15: Solicitar sangre de estabilización a Banco de Sangre (v0.3.0).
/// Un componente por solicitud. Si Banco no responde, queda PENDIENTE_ENVIO y se reintenta
/// mandando otra vez el mismo componente y cantidad (se reutiliza el mismo UID, no se duplica).
/// </summary>
[AutorizarRoles(RolesUrgencias.Medico)]
public sealed record SolicitarSangreEstabilizacionCommand(
    string Folio,
    ComponenteSanguineo Componente,
    int Cantidad,
    PrioridadSangre Prioridad)
    : ICommand<Resultado<SolicitudSangreResponse>>;

/// <summary>Estado de una solicitud de sangre tal como la guarda Urgencias.</summary>
public sealed record SolicitudSangreResponse(
    string Folio,
    Guid UidSolicitudOrigen,
    string? FolioBancoSangre,
    string Componente,
    int Solicitadas,
    int Entregadas,
    int Pendientes,
    string Estado,
    bool PendienteEnvio,
    IReadOnlyList<string> Avisos)
{
    public static SolicitudSangreResponse Desde(
        string folio,
        SolicitudSangreEstabilizacion solicitud,
        bool pendienteEnvio,
        IReadOnlyList<string> avisos) =>
        new(folio,
            solicitud.Id,
            solicitud.FolioBancoSangre,
            CodigosBancoSangre.DeComponente(solicitud.Componente),
            solicitud.Solicitadas,
            solicitud.Entregadas,
            solicitud.Pendientes,
            solicitud.EstadoBanco,
            pendienteEnvio,
            avisos);
}
