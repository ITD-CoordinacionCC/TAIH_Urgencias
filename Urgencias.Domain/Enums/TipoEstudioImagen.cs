namespace Urgencias.Domain.Enums;

/// <summary>
/// Estudios del catálogo de Imagenología (lista final pendiente de su parte).
/// Los códigos que viajan ("RADIOGRAFIA_TORAX", ...) están en CodigosImagenologia.
/// </summary>
public enum TipoEstudioImagen
{
    RadiografiaTorax = 1,
    RadiografiaPortatil = 2,
    UltrasonidoAbdominal = 3,
    TomografiaCraneo = 4,
    ResonanciaRodilla = 5,
    Fluoroscopia = 6
}
