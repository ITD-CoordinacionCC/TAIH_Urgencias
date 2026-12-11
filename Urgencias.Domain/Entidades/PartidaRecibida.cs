namespace Urgencias.Domain.Entidades;

/// <summary>Cantidad que Urgencias acepta de un insumo al recibir una salida de Almacén.</summary>
public sealed class PartidaRecibida
{
    public string Clave { get; init; } = string.Empty;
    public int CantidadAceptada { get; init; }
}
