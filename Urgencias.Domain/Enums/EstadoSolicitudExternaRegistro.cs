namespace Urgencias.Domain.Enums;

/// <summary>
/// Ciclo de vida interno de una solicitud saliente en la colección "solicitudes_externas".
/// Regla CONTRATO-HOSPITAL.md: si el otro módulo no responde en 5 s, el pedido queda PENDIENTE para reintento.
/// </summary>
public enum EstadoSolicitudExternaRegistro
{
    Pendiente = 1,
    Enviada = 2,
    ErrorTransitorio = 3,
    Rechazada = 4,
    Atendida = 5,
    Cancelada = 6
}
