namespace Urgencias.Domain.Entidades;

/// <summary>Lo que Farmacia surtió de cada medicamento de la receta (CU19).</summary>
public sealed class PartidaSurtida
{
    public string ClaveCuadroBasico { get; init; } = string.Empty;
    public int Solicitada { get; init; }
    public int Surtida { get; init; }
}
