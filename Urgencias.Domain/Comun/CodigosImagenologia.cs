using Urgencias.Domain.Enums;

namespace Urgencias.Domain.Comun;

/// <summary>
/// Códigos que viajan a Imagenología (campo "estudio" y "prioridad" de POST /api/solicitudes).
/// </summary>
public static class CodigosImagenologia
{
    public static string DeEstudio(TipoEstudioImagen estudio) => estudio switch
    {
        TipoEstudioImagen.RadiografiaTorax => "RADIOGRAFIA_TORAX",
        TipoEstudioImagen.RadiografiaPortatil => "RADIOGRAFIA_PORTATIL",
        TipoEstudioImagen.UltrasonidoAbdominal => "ULTRASONIDO_ABDOMINAL",
        TipoEstudioImagen.TomografiaCraneo => "TOMOGRAFIA_CRANEO",
        TipoEstudioImagen.ResonanciaRodilla => "RESONANCIA_RODILLA",
        TipoEstudioImagen.Fluoroscopia => "FLUOROSCOPIA",
        _ => throw new ArgumentOutOfRangeException(nameof(estudio), estudio, "Estudio no válido.")
    };

    public static string DePrioridad(PrioridadEstudioImagen prioridad) => prioridad switch
    {
        PrioridadEstudioImagen.Normal => "NORMAL",
        PrioridadEstudioImagen.Urgente => "URGENTE",
        PrioridadEstudioImagen.Critica => "CRITICA",
        _ => throw new ArgumentOutOfRangeException(nameof(prioridad), prioridad, "Prioridad no válida.")
    };
}
