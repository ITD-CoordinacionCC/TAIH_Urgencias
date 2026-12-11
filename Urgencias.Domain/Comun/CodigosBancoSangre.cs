using Urgencias.Domain.Enums;

namespace Urgencias.Domain.Comun;

/// <summary>
/// Códigos que viajan a Banco de Sangre y a Quirófano (catálogo v0.3.0).
/// </summary>
public static class CodigosBancoSangre
{
    public const string EstadoRecibida = "recibida";
    public const string EstadoEnRevision = "en_revision";
    public const string EstadoRequiereCorreccion = "requiere_correccion";
    public const string EstadoEnAtencion = "en_atencion";
    public const string EstadoEntregada = "entregada";
    public const string EstadoRechazada = "rechazada";
    public const string EstadoCancelada = "cancelada";

    /// <summary>Estado local: Banco no respondió y la solicitud se reintenta con el mismo UID.</summary>
    public const string EstadoPendienteEnvio = "PENDIENTE_ENVIO";

    public static string DeComponente(ComponenteSanguineo componente) => componente switch
    {
        ComponenteSanguineo.Eritrocitos => "ERITROCITOS",
        ComponenteSanguineo.PlasmaFrescoCongelado => "PLASMA_FRESCO_CONGELADO",
        ComponenteSanguineo.Plaquetas => "PLAQUETAS",
        ComponenteSanguineo.Crioprecipitado => "CRIOPRECIPITADO",
        _ => throw new ArgumentOutOfRangeException(nameof(componente), componente, "Componente sanguíneo no válido.")
    };

    public static string DePrioridad(PrioridadSangre prioridad) => prioridad switch
    {
        PrioridadSangre.Normal => "NORMAL",
        PrioridadSangre.Urgente => "URGENTE",
        _ => throw new ArgumentOutOfRangeException(nameof(prioridad), prioridad, "Prioridad no válida.")
    };

    /// <summary>Rechazada o cancelada: ya no se entregará nada más de esa solicitud.</summary>
    /// <summary>Para CU23: estado de Banco al estado general (Pendiente, Aceptada, Rechazada o Atendida).</summary>
    public static EstadoSolicitud AEstadoGenerico(string? estado)
    {
        if (string.IsNullOrWhiteSpace(estado) ||
            string.Equals(estado, EstadoPendienteEnvio, StringComparison.OrdinalIgnoreCase))
        {
            return EstadoSolicitud.Pendiente;
        }

        if (string.Equals(estado, EstadoEntregada, StringComparison.OrdinalIgnoreCase))
        {
            return EstadoSolicitud.Atendida;
        }

        return EsEstadoCerrado(estado) ? EstadoSolicitud.Rechazada : EstadoSolicitud.Aceptada;
    }

    public static bool EsEstadoCerrado(string? estado) =>
        string.Equals(estado, EstadoRechazada, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(estado, EstadoCancelada, StringComparison.OrdinalIgnoreCase);
}
