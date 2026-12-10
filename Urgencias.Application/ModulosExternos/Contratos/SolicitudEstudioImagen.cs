using Urgencias.Domain.Enums;

namespace Urgencias.Application.ModulosExternos.Contratos;

/// <summary>
/// Lo que Urgencias manda a Imagenología (CU22): POST /api/solicitudes con moduloOrigen URG
/// y una claveOrigen propia por pedido. Imagenología no pide región anatómica ni nivel de triage.
/// Suposición: los demás campos se ajustan cuando Imagenología confirme su contrato con Urgencias.
/// </summary>
public sealed record SolicitudEstudioImagen(
    string FolioSolicitud,
    string FolioIngreso,
    Guid PacienteUuid,
    TipoEstudioImagen Tipo,
    PrioridadEstudioImagen Prioridad,
    string DiagnosticoPresuntivoCie10,
    string SolicitadoPor);
