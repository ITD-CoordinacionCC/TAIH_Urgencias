namespace Urgencias.Application.ModulosExternos.Contratos;

/// <summary>
/// Medicamento encontrado en el Cuadro Básico del ISSSTE (lo usa CU19 para validar).
/// </summary>
public sealed record MedicamentoCuadroBasico(
    string Clave,
    string Descripcion);
