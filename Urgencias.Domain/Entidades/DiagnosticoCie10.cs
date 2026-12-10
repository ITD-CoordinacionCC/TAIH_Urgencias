using System.Text.RegularExpressions;

namespace Urgencias.Domain.Entidades;

/// <summary>
/// Entrada del catálogo CIE-10 (colección "catalogo_cie10").
/// El Id es el código normalizado (sin punto y en mayúsculas), así un mismo código
/// escrito como "I21.9" o "i219" siempre encuentra el mismo registro.
/// </summary>
public sealed class DiagnosticoCie10
{
    private static readonly Regex FormatoCodigoCompleto = new(
        @"^[A-Z][0-9]{2}(\.?[0-9A-Z]{1,4})?$",
        RegexOptions.CultureInvariant,
        TimeSpan.FromMilliseconds(100));

    private static readonly Regex FormatoPrefijoCodigo = new(
        @"^[A-Z][0-9]{1,2}(\.?[0-9A-Z]{0,4})?$",
        RegexOptions.CultureInvariant,
        TimeSpan.FromMilliseconds(100));

    /// <summary>Código normalizado, por ejemplo "I219".</summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>Código como se muestra, por ejemplo "I21.9".</summary>
    public string Codigo { get; init; } = string.Empty;

    public string Descripcion { get; init; } = string.Empty;

    public static DiagnosticoCie10 Crear(string codigo, string descripcion) => new()
    {
        Id = NormalizarCodigo(codigo),
        Codigo = codigo.Trim().ToUpperInvariant(),
        Descripcion = descripcion.Trim()
    };

    public static string NormalizarCodigo(string? codigo) =>
        string.IsNullOrWhiteSpace(codigo)
            ? string.Empty
            : codigo.Trim().Replace(".", string.Empty, StringComparison.Ordinal).ToUpperInvariant();

    /// <summary>True si el texto tiene la forma de un código CIE-10 completo (por ejemplo "I21.9" o "K37").</summary>
    public static bool TieneFormatoCodigo(string? codigo) =>
        !string.IsNullOrWhiteSpace(codigo) &&
        FormatoCodigoCompleto.IsMatch(codigo.Trim().ToUpperInvariant());

    /// <summary>True si el texto parece el inicio de un código (por ejemplo "I21"), para buscar por código y no por descripción.</summary>
    public static bool PareceCodigo(string? texto) =>
        !string.IsNullOrWhiteSpace(texto) &&
        FormatoPrefijoCodigo.IsMatch(texto.Trim().ToUpperInvariant());
}