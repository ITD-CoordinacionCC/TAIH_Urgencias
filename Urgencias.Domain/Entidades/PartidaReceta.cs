using Urgencias.Domain.Enums;

namespace Urgencias.Domain.Entidades;

/// <summary>Un medicamento dentro de la receta (CU19).</summary>
public sealed class PartidaReceta
{
    public string ClaveCuadroBasico { get; init; } = string.Empty;
    public string Descripcion { get; init; } = string.Empty;
    public string Dosis { get; init; } = string.Empty;
    public ViaAdministracion Via { get; init; }
    public string Frecuencia { get; init; } = string.Empty;
    public int Cantidad { get; init; }
}
