using System.Globalization;

namespace Urgencias.Application.ModulosExternos.Contratos;

/// <summary>
/// Fechas entre módulos: hora local de México sin zona (yyyy-MM-ddTHH:mm:ss), según el contrato del hospital.
/// México no usa horario de verano desde 2022; si el sistema no tiene la zona, se usa UTC-6 fijo.
/// </summary>
public static class HoraMexico
{
    private static readonly TimeZoneInfo Zona = ObtenerZona();

    public static string Formatear(DateTimeOffset utc) =>
        TimeZoneInfo.ConvertTime(utc, Zona).ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture);

    public static string? Formatear(DateTimeOffset? utc) => utc is { } valor ? Formatear(valor) : null;

    private static TimeZoneInfo ObtenerZona()
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById("America/Mexico_City");
        }
        catch (TimeZoneNotFoundException)
        {
            return TimeZoneInfo.CreateCustomTimeZone("Mexico-UTC-6", TimeSpan.FromHours(-6), "México", "México");
        }
    }
}
