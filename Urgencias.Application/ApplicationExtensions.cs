using FluentValidation;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Urgencias.Application.Comun.Behaviors;

namespace Urgencias.Application;

public static class ApplicationExtensions
{
    /// <summary>
    /// Registra MediatR 12, todos los validadores de FluentValidation y los 3 Pipeline Behaviors
    /// en el orden exacto: Logging -> Autorización -> Validación -> Handler.
    /// </summary>
    public static IServiceCollection AgregarApplication(this IServiceCollection services)
    {
        var assembly = typeof(ApplicationExtensions).Assembly;

        services.AddMediatR(cfg =>
        {
            cfg.RegisterServicesFromAssembly(assembly);
            cfg.AddOpenBehavior(typeof(LoggingBehavior<,>));
            cfg.AddOpenBehavior(typeof(AuthorizationBehavior<,>));
            cfg.AddOpenBehavior(typeof(ValidationBehavior<,>));
        });

        services.AddValidatorsFromAssembly(assembly);

        return services;
    }
}
