using Urgencias.Domain.Enums;

namespace Urgencias.Domain.Comun;

/// <summary>
/// Estados de una receta en Servicio de Farmacias (CU19 y CU23).
/// [Suposición] Farmacia (equipo 5) no ha publicado su API: son los estados del resumen de integración
/// y se ajustan cuando la publiquen.
/// </summary>
public static class CodigosFarmacia
{
    public const string EstadoListaParaRecoger = "LISTA_PARA_RECOGER";
    public const string EstadoParcialConVale = "PARCIAL_CON_VALE";
    public const string EstadoRechazada = "RECHAZADA";

    /// <summary>Estado propio de Urgencias: la receta se guardó pero Farmacia no respondió.</summary>
    public const string EstadoPendienteEnvio = "PENDIENTE_ENVIO";

    public static EstadoSolicitud AEstadoGenerico(string? estado) => estado?.ToUpperInvariant() switch
    {
        EstadoListaParaRecoger => EstadoSolicitud.Atendida,
        EstadoParcialConVale => EstadoSolicitud.Aceptada,
        EstadoRechazada => EstadoSolicitud.Rechazada,
        _ => EstadoSolicitud.Pendiente
    };
}
