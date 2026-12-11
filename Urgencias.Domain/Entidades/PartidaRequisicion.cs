namespace Urgencias.Domain.Entidades;

/// <summary>
/// Una partida de la requisición a Almacén: el insumo y sus cantidades según el seguimiento de Almacén.
/// Al crearla solo se conoce Solicitada (y Pendiente = Solicitada).
/// </summary>
public sealed class PartidaRequisicion
{
    public string Clave { get; init; } = string.Empty;
    public string Nombre { get; init; } = string.Empty;
    public string Unidad { get; init; } = string.Empty;
    public int Solicitada { get; init; }
    public int Aprobada { get; init; }
    public int Despachada { get; init; }
    public int Entregada { get; init; }
    public int Cancelada { get; init; }
    public int Pendiente { get; init; }
}
