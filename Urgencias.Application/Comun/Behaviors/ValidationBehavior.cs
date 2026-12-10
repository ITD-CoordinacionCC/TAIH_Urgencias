using FluentValidation;
using MediatR;
using Urgencias.Application.Comun.Excepciones;

namespace Urgencias.Application.Comun.Behaviors;

/// <summary>
/// Pipeline Behavior 3: Validación automática de Commands y Queries usando FluentValidation.
/// Incluye validaciones de negocio, tipos y protección contra operadores de inyección NoSQL.
/// </summary>
public sealed class ValidationBehavior<TRequest, TResponse> : IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull
{
    private readonly IEnumerable<IValidator<TRequest>> _validators;

    public ValidationBehavior(IEnumerable<IValidator<TRequest>> validators)
    {
        _validators = validators;
    }

    public async Task<TResponse> Handle(
        TRequest request,
        RequestHandlerDelegate<TResponse> next,
        CancellationToken cancellationToken)
    {
        if (!_validators.Any())
        {
            return await next();
        }

        var contexto = new ValidationContext<TRequest>(request);
        var resultados = await Task.WhenAll(
            _validators.Select(v => v.ValidateAsync(contexto, cancellationToken)));

        var errores = resultados
            .SelectMany(r => r.Errors)
            .Where(f => f is not null)
            .GroupBy(f => f.PropertyName)
            .ToDictionary(
                g => g.Key,
                g => g.Select(f => f.ErrorMessage).Distinct().ToArray());

        if (errores.Count > 0)
        {
            throw new ValidacionNegocioException(errores);
        }

        return await next();
    }
}
