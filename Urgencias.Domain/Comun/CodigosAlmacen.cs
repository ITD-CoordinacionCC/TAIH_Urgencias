using Urgencias.Domain.Enums;

namespace Urgencias.Domain.Comun;

/// <summary>
/// Estados y códigos que maneja Almacén en sus requisiciones (contrato cerrado).
/// </summary>
public static class CodigosAlmacen
{
    public const string EstadoSolicitada = "SOLICITADA";
    public const string EstadoAutorizada = "AUTORIZADA";
    public const string EstadoEnSurtido = "EN_SURTIDO";
    public const string EstadoSurtida = "SURTIDA";
    public const string EstadoSurtidaParcial = "SURTIDA_PARCIAL";
    public const string EstadoRecibida = "RECIBIDA";
    public const string EstadoRechazada = "RECHAZADA";
    public const string EstadoCancelada = "CANCELADA";

    /// <summary>Estado local: Almacén no respondió y se reintenta con el mismo borradorId.</summary>
    public const string EstadoPendienteEnvio = "PENDIENTE_ENVIO";

    public static string DePrioridad(PrioridadInsumos prioridad) => prioridad switch
    {
        PrioridadInsumos.Normal => "NORMAL",
        PrioridadInsumos.Urgente => "URGENTE",
        _ => throw new ArgumentOutOfRangeException(nameof(prioridad), prioridad, "Prioridad no válida.")
    };

    /// <summary>Almacén ya entregó lo que iba a entregar (SURTIDA o RECIBIDA).</summary>
    public static bool EsSurtidaCompleta(string? estado) =>
        string.Equals(estado, EstadoSurtida, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(estado, EstadoRecibida, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Estado genérico para CU23: SURTIDA o RECIBIDA = atendida; RECHAZADA o CANCELADA = rechazada;
    /// SOLICITADA o PENDIENTE_ENVIO = pendiente; AUTORIZADA/EN_SURTIDO/SURTIDA_PARCIAL = aceptada.
    /// </summary>
    public static EstadoSolicitud AEstadoGenerico(string? estado) => estado?.ToUpperInvariant() switch
    {
        EstadoSurtida or EstadoRecibida => EstadoSolicitud.Atendida,
        EstadoRechazada or EstadoCancelada => EstadoSolicitud.Rechazada,
        EstadoSolicitada or EstadoPendienteEnvio or null or "" => EstadoSolicitud.Pendiente,
        _ => EstadoSolicitud.Aceptada
    };
}
