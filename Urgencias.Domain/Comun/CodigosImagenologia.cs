using Urgencias.Domain.Enums;

namespace Urgencias.Domain.Comun;

/// <summary>
/// Códigos que viajan a Imagenología (campos "estudio" y "prioridad" de POST /api/solicitudes)
/// y estados que devuelve su GET /api/solicitudes/{folioSolicitud}.
/// </summary>
public static class CodigosImagenologia
{
    public const string EstadoSolicitada = "SOLICITADA";
    public const string EstadoProgramada = "PROGRAMADA";
    public const string EstadoEnSala = "EN_SALA";
    public const string EstadoRealizada = "REALIZADA";
    public const string EstadoInformada = "INFORMADA";
    public const string EstadoCancelada = "CANCELADA";
    public const string EstadoRechazada = "RECHAZADA";

    /// <summary>Estado local: Imagenología no respondió y se reintenta con la misma claveOrigen.</summary>
    public const string EstadoPendienteEnvio = "PENDIENTE_ENVIO";

    public static string DeEstudio(TipoEstudioImagen estudio) => estudio switch
    {
        TipoEstudioImagen.Radiografia => "RADIOGRAFIA",
        TipoEstudioImagen.RadiografiaPortatil => "RADIOGRAFIA_PORTATIL",
        TipoEstudioImagen.Fluoroscopia => "FLUOROSCOPIA",
        TipoEstudioImagen.Ultrasonido => "ULTRASONIDO",
        TipoEstudioImagen.Tomografia => "TOMOGRAFIA",
        TipoEstudioImagen.Resonancia => "RESONANCIA",
        _ => throw new ArgumentOutOfRangeException(nameof(estudio), estudio, "Estudio no válido.")
    };

    public static string DePrioridad(PrioridadEstudioImagen prioridad) => prioridad switch
    {
        PrioridadEstudioImagen.Normal => "NORMAL",
        PrioridadEstudioImagen.Urgente => "URGENTE",
        _ => throw new ArgumentOutOfRangeException(nameof(prioridad), prioridad, "Prioridad no válida.")
    };

    /// <summary>
    /// Estado genérico para CU23 (consultar estado de todas las solicitudes):
    /// INFORMADA = atendida; CANCELADA o RECHAZADA = rechazada;
    /// SOLICITADA o PENDIENTE_ENVIO = pendiente; PROGRAMADA/EN_SALA/REALIZADA = aceptada.
    /// </summary>
    public static EstadoSolicitud AEstadoGenerico(string? estado) => estado?.ToUpperInvariant() switch
    {
        EstadoInformada => EstadoSolicitud.Atendida,
        EstadoCancelada or EstadoRechazada => EstadoSolicitud.Rechazada,
        EstadoSolicitada or EstadoPendienteEnvio or null or "" => EstadoSolicitud.Pendiente,
        _ => EstadoSolicitud.Aceptada
    };
}
