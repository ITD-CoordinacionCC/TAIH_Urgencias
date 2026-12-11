using Urgencias.Domain.Comun;
using Urgencias.Domain.Enums;

namespace Urgencias.Application.ModulosExternos.Contratos;

/// <summary>
/// POST /api/solicitudes de Imagenología (CU22). ClaveOrigen es única por pedido y se reutiliza
/// al reintentar: Imagenología responde 200 con el mismo folio y no duplica la solicitud.
/// </summary>
public sealed record SolicitudEstudioImagen(
    Guid ClaveOrigen,
    string FolioReferencia,
    Guid PacienteUuid,
    TipoEstudioImagen Estudio,
    PrioridadEstudioImagen Prioridad,
    Guid MedicoSolicitanteUuid,
    string? Indicaciones);

/// <summary>Respuesta del POST: folio de Imagenología (IMG-2026-000001) y estado (SOLICITADA).</summary>
public sealed record AcuseSolicitudEstudio(
    string FolioSolicitud,
    string Estado);

/// <summary>Datos de la realización (null hasta que el estudio se realiza). RealizadoEn ya en hora local sin zona.</summary>
public sealed record RealizacionEstudioDto(
    string? AccessionNumber,
    string? DicomStudyInstanceUid,
    string? PacsStudyId,
    DateTime? RealizadoEn);

/// <summary>
/// Informe radiológico (null hasta INFORMADA). Se usan los nombres de Imagenología tal cual
/// (hallazgos, impresion, fechaInterpretacion, radiologoUuid). FechaInterpretacion ya en hora local sin zona.
/// </summary>
public sealed record InformeRadiologicoDto(
    string? Hallazgos,
    string? Impresion,
    DateTime? FechaInterpretacion,
    Guid? RadiologoUuid,
    bool Firmado);

/// <summary>
/// GET /api/solicitudes/{folioSolicitud}. Estados: SOLICITADA, PROGRAMADA, EN_SALA, REALIZADA,
/// INFORMADA, CANCELADA o RECHAZADA. FechaActualizacion llega en hora local sin zona.
/// </summary>
public sealed record EstadoEstudioImagenDto(
    string FolioSolicitud,
    string? Estudio,
    string Estado,
    DateTime? FechaActualizacion,
    string? MotivoCancelacion,
    RealizacionEstudioDto? Realizacion,
    InformeRadiologicoDto? Informe)
{
    /// <summary>Para CU23: el resultado es la impresión del informe, si ya está informado.</summary>
    public EstadoSolicitudExterna AEstadoGenerico(DateTimeOffset consultadoEn) =>
        new(FolioSolicitud, CodigosImagenologia.AEstadoGenerico(Estado), Informe?.Impresion, consultadoEn);
}

/// <summary>Estudio del catálogo activo (GET /api/catalogo/estudios). Codigo es el que va en "estudio".</summary>
public sealed record EstudioCatalogoDto(
    string Codigo,
    string Nombre,
    string? Modalidad,
    bool RequiereContraste,
    string? Indicaciones);
