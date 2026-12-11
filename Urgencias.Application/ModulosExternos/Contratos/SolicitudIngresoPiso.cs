using Urgencias.Domain.Enums;

namespace Urgencias.Application.ModulosExternos.Contratos;

/// <summary>
/// Diagnóstico en el formato que piden Expediente Clínico y Piso Hospitalario.
/// Tipo: PRINCIPAL | SECUNDARIO. Certeza: PRESUNTIVO | DEFINITIVO.
/// </summary>
public sealed record DiagnosticoContrato(
    string CodigoCie10,
    string Descripcion,
    string Tipo,
    string Certeza);

/// <summary>Disponibilidad de lugares por servicio en Piso Hospitalario.</summary>
public sealed record DisponibilidadPisoDto(
    ServicioDestinoPiso Servicio,
    int CamasDisponibles);

/// <summary>
/// Lo que Urgencias manda a Piso Hospitalario (CU25).
/// Piso confirmó su contrato el 10 dic 2026 (POST /api/reservas-cama); el cliente HTTP lo traduce a su formato.
/// </summary>
public sealed record SolicitudIngresoPiso(
    Guid ClaveOrigen,
    string FolioReferencia,
    Guid PacienteUuid,
    Guid MedicoSolicitanteUuid,
    ServicioDestinoPiso ServicioDestino,
    IReadOnlyList<DiagnosticoContrato> Diagnosticos,
    bool EsUrgente,
    string Motivo,
    int? EdadPaciente,
    bool? PacienteEmbarazada,
    IReadOnlyList<SangreEstabilizacion> SangreEstabilizacion);

/// <summary>Respuesta de Piso al recibir la solicitud (201, o 200 si es un reenvío).</summary>
public sealed record AcuseSolicitudIngresoPiso(
    string FolioSolicitud,
    string Estado,
    DateTime? FechaSolicitud);

/// <summary>Cama asignada por Piso (null mientras no se asigne).</summary>
public sealed record CamaAsignadaDto(
    string ClaveCama,
    string? Servicio,
    DateTime? FechaAsignacion);

/// <summary>
/// Estado de una solicitud de ingreso a Piso.
/// Estados de Piso: SOLICITADA → ASIGNADA (habitación y cama) → PACIENTE_INGRESADO, o RECHAZADA.
/// </summary>
public sealed record EstadoSolicitudIngresoPisoDto(
    string FolioSolicitud,
    string? FolioReferencia,
    string Estado,
    string? MotivoRechazo,
    CamaAsignadaDto? Cama);
