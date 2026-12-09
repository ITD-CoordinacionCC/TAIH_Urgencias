using Urgencias.Domain.Enums;

namespace Urgencias.Application.ModulosExternos.Contratos;

/// <summary>
/// Respuesta del otro módulo al recibir una solicitud.
/// Si la acepta trae su folio; si la rechaza trae el motivo.
/// </summary>
public sealed record AcuseSolicitudExterna(
    string? FolioExterno,
    EstadoSolicitud Estado,
    string? Motivo);
