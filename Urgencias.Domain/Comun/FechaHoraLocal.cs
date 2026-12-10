namespace Urgencias.Domain.Comun;

/// <summary>
/// Regla de CONTRATO-HOSPITAL.md: las fechas hacia/desde el hospital viajan en hora local
/// sin indicador de zona (DateTimeKind.Unspecified -> "2026-12-09T23:55:00").
/// Incluye conversor para módulos que envían UTC con "Z" (como Banco de Sangre).
/// </summary>
public static class FechaHoraLocal
{
    public static DateTime Ahora()
    {
        var local = DateTime.Now;
        return new DateTime(local.Year, local.Month, local.Day, local.Hour, local.Minute, local.Second, DateTimeKind.Unspecified);
    }

    public static DateTime ConvertirDeUtcALocalSinZona(DateTimeOffset fechaUtc)
    {
        var local = fechaUtc.ToLocalTime().DateTime;
        return new DateTime(local.Year, local.Month, local.Day, local.Hour, local.Minute, local.Second, DateTimeKind.Unspecified);
    }
}
