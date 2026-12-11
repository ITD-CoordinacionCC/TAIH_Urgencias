namespace Urgencias.Application.CasosUso.Medicamentos;

/// <summary>
/// Resultado de revisar alergias (CU18). Verificado = false cuando no se pudo consultar Expediente Clínico.
/// </summary>
public sealed record ResultadoVerificacionAlergias(
    bool Verificado,
    IReadOnlyList<string> Alergias,
    IReadOnlyList<string> Coincidencias,
    string? Aviso);
