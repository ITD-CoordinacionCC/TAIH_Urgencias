namespace Urgencias.Domain.Enums;

/// <summary>
/// Estudios del catálogo de Imagenología (contrato confirmado el 10 dic 2026).
/// Los códigos que viajan ("RADIOGRAFIA", "TOMOGRAFIA", ...) están en CodigosImagenologia.
/// </summary>
public enum TipoEstudioImagen
{
    Radiografia = 1,
    RadiografiaPortatil = 2,
    Fluoroscopia = 3,
    Ultrasonido = 4,
    Tomografia = 5,
    Resonancia = 6
}
