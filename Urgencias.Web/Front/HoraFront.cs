namespace Urgencias.Web.Front;

/// <summary>
/// Los campos datetime-local del navegador llegan sin zona: se interpretan como hora de México.
/// México no usa horario de verano desde 2022; si el sistema no tiene la zona, se usa UTC-6 fijo.
/// </summary>
public static class HoraFront
{
    private static readonly TimeZoneInfo Zona = ObtenerZona();

    public static DateTimeOffset DesdeLocal(DateTime local)
    {
        var sinZona = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);
        return new DateTimeOffset(sinZona, Zona.GetUtcOffset(sinZona));
    }

    /// <summary>Hora actual de México, recortada a minutos, para prellenar formularios.</summary>
    public static DateTime AhoraLocal()
    {
        var ahora = TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, Zona).DateTime;
        return new DateTime(ahora.Year, ahora.Month, ahora.Day, ahora.Hour, ahora.Minute, 0, DateTimeKind.Unspecified);
    }

    public static string Mostrar(DateTimeOffset utc) => TimeZoneInfo.ConvertTime(utc, Zona).ToString("dd/MM HH:mm");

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
