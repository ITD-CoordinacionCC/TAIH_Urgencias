using Urgencias.Application.Comun;
using Urgencias.Application.Comun.Seguridad;
using Urgencias.Domain.Constantes;
using Urgencias.Domain.Enums;

namespace Urgencias.Application.CasosUso.Imagenologia.SolicitarEstudioImagen;

/// <summary>
/// CU22: Solicitar estudio de imagenología.
/// - Si no se manda prioridad, se toma del triage: Rojo o Naranja = URGENTE; lo demás = NORMAL.
/// - El UUID del médico sale del claim "personalUuid".
/// - Si Imagenología no responde, queda pendiente: se reintenta mandando la misma ClaveOrigen
///   que devolvió la respuesta, así no se duplica.
/// </summary>
[AutorizarRoles(RolesUrgencias.Medico)]
public sealed record SolicitarEstudioImagenCommand(
    string Folio,
    TipoEstudioImagen Estudio,
    PrioridadEstudioImagen? Prioridad = null,
    string? Indicaciones = null,
    Guid? ClaveOrigen = null)
    : ICommand<Resultado<SolicitarEstudioImagenResponse>>;

/// <summary>Si Imagenología no respondió, Pendiente = true y FolioSolicitudImagenologia queda en null.</summary>
public sealed record SolicitarEstudioImagenResponse(
    string Folio,
    Guid ClaveOrigen,
    string? FolioSolicitudImagenologia,
    string Estudio,
    string Prioridad,
    string Estado,
    bool Pendiente);
