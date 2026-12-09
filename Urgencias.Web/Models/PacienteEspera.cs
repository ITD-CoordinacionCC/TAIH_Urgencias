namespace Urgencias.Web.Models;

public enum Prioridad { Rojo = 1, Naranja = 2, Amarillo = 3, Verde = 4, Azul = 5 }

public static class EstadosIngreso
{
    public const string EsperaTriage = "En espera de triage";
    public const string EsperaAtencion = "En espera de atención";
    public const string EnAtencion = "En atención";

    public static readonly string[] Todos = { EsperaTriage, EsperaAtencion, EnAtencion };
}

public record PacienteEspera(
    string Folio,
    Guid PacienteId,
    string Nombre,
    Prioridad Prioridad,
    string Motivo,
    string? Consultorio,
    string Estado,
    DateTime HoraLlegada)
{
    public TimeSpan TiempoEspera => DateTime.Now - HoraLlegada;
}