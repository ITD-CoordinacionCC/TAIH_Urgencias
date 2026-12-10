using System.Text.RegularExpressions;
using FluentValidation;

namespace Urgencias.Application.Comun.Validacion;

/// <summary>
/// Reglas reutilizables contra inyección de operadores NoSQL en MongoDB ($ne, $where, $gt, etc.)
/// y caracteres de control peligrosos (como bytes nulos).
/// Se complementa en Infrastructure usando siempre filtros fuertemente tipados (Builders&lt;T&gt;.Filter).
/// </summary>
public static partial class ReglasAntiInyeccionNoSql
{
    // Detecta operadores de MongoDB (p. ej. $ne, $where, $regex, $expr, $gt, $or, $function)
    [GeneratedRegex(@"\$(ne|eq|gt|gte|lt|lte|in|nin|and|or|not|nor|exists|type|expr|jsonSchema|mod|regex|text|where|elemMatch|size|bitsAllClear|bitsAllSet|bitsAnyClear|bitsAnySet|function|accumulator|lookup|merge|out)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex OperadoresMongoRegex();

    public static bool EsTextoSeguroParaNoSql(string? valor)
    {
        if (string.IsNullOrEmpty(valor))
        {
            return true;
        }

        if (valor.Contains('\0'))
        {
            return false;
        }

        return !OperadoresMongoRegex().IsMatch(valor);
    }

    public static IRuleBuilderOptions<T, string?> SinOperadoresNoSql<T>(this IRuleBuilder<T, string?> ruleBuilder) =>
        ruleBuilder
            .Must(EsTextoSeguroParaNoSql)
            .WithMessage("El campo '{PropertyName}' contiene caracteres u operadores no permitidos.");
}
