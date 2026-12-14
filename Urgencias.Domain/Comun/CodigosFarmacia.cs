using Urgencias.Domain.Enums;

namespace Urgencias.Domain.Comun;

/// <summary>
/// Estados de una receta en Servicio de Farmacias (CU19 y CU23).
/// Los de la API real de Farmacia (equipo 5, TAIH_Farmacias) están confirmados por su cliente HTTP.
/// LISTA_PARA_RECOGER y PARCIAL_CON_VALE los usa el simulador.
/// </summary>
public static class CodigosFarmacia
{
    // API real de Farmacia
    public const string EstadoRecibida = "RECIBIDA";
    public const string EstadoEnValidacion = "EN_VALIDACION";
    public const string EstadoEntregada = "ENTREGADA";
    public const string EstadoRechazada = "RECHAZADA";
    public const string EstadoCancelada = "CANCELADA";
    public const string EstadoVencida = "VENCIDA";

    // Simulador
    public const string EstadoListaParaRecoger = "LISTA_PARA_RECOGER";
    public const string EstadoParcialConVale = "PARCIAL_CON_VALE";

    /// <summary>Estado propio de Urgencias: la receta se guardó pero Farmacia no respondió.</summary>
    public const string EstadoPendienteEnvio = "PENDIENTE_ENVIO";

    /// <summary>
    /// Para CU23: misma traducción que el cliente HTTP de Farmacia. Un estado que no se conozca
    /// se toma como Aceptada (Farmacia ya la tiene).
    /// </summary>
    public static EstadoSolicitud AEstadoGenerico(string? estado) => estado?.Trim().ToUpperInvariant() switch
    {
        EstadoEntregada => EstadoSolicitud.Atendida,
        EstadoRechazada or EstadoCancelada or EstadoVencida => EstadoSolicitud.Rechazada,
        EstadoRecibida or EstadoEnValidacion or EstadoListaParaRecoger or EstadoParcialConVale or EstadoPendienteEnvio or null or "" => EstadoSolicitud.Pendiente,
        _ => EstadoSolicitud.Aceptada
    };
}
