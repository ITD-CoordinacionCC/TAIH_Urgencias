using System.Globalization;
using System.Text;

namespace Urgencias.Application.CasosUso.Medicamentos;

/// <summary>
/// Compara las alergias de Expediente Clínico (texto libre) con el nombre de un medicamento (CU18 y CU19).
/// Quita acentos y mayúsculas, y busca cada palabra significativa de la alergia dentro del medicamento.
/// Limitación: no conoce familias de medicamentos ("AINEs" no coincide con "Ketorolaco"),
/// por eso CU18 siempre regresa también la lista completa de alergias.
/// </summary>
public static class ComparadorAlergias
{
    private const int LongitudMinimaPalabra = 4;

    private static readonly char[] Separadores = [' ', ',', ';', '.', ':', '/', '(', ')', '-', '+'];

    // Palabras que aparecen en muchos medicamentos o en la forma de escribir la alergia y no identifican nada.
    private static readonly HashSet<string> PalabrasIgnoradas = new(StringComparer.Ordinal)
    {
        "ALERGIA", "ALERGIAS", "ALERGICO", "ALERGICA", "PARA", "SEVERA", "LEVE", "MODERADA",
        "MEDICAMENTO", "MEDICAMENTOS", "ACIDO", "SODIO", "POTASIO", "CLORURO", "CLORHIDRATO", "SULFATO",
        "SOLUCION", "INYECTABLE", "TABLETA", "TABLETAS", "CAPSULA", "CAPSULAS", "JARABE", "SUSPENSION", "AMPOLLETA"
    };

    public static bool Coincide(string? alergia, string? medicamento)
    {
        var medicamentoNormalizado = Normalizar(medicamento);
        if (medicamentoNormalizado.Length == 0)
        {
            return false;
        }

        return PalabrasClave(alergia).Any(palabra =>
            medicamentoNormalizado.Contains(palabra, StringComparison.Ordinal) ||
            (palabra.Length > LongitudMinimaPalabra && palabra.EndsWith('S') &&
             medicamentoNormalizado.Contains(palabra[..^1], StringComparison.Ordinal)));
    }

    public static string Normalizar(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto))
        {
            return string.Empty;
        }

        var descompuesto = texto.Trim().Normalize(NormalizationForm.FormD);
        var sinAcentos = new string(descompuesto
            .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
            .ToArray());

        return sinAcentos.Normalize(NormalizationForm.FormC).ToUpperInvariant();
    }

    private static IEnumerable<string> PalabrasClave(string? alergia) =>
        Normalizar(alergia)
            .Split(Separadores, StringSplitOptions.RemoveEmptyEntries)
            .Where(palabra => palabra.Length >= LongitudMinimaPalabra && !PalabrasIgnoradas.Contains(palabra));
}
