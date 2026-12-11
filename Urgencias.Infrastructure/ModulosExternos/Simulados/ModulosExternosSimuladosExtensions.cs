using Microsoft.Extensions.DependencyInjection;
using Urgencias.Application.ModulosExternos;

namespace Urgencias.Infrastructure.ModulosExternos.Simulados;

public static class ModulosExternosSimuladosExtensions
{
    /// <summary>
    /// Registra los clientes simulados de Banco de Sangre, Farmacia y Almacén.
    /// Imagenología ya tiene cliente HTTP: se elige simulado o HTTP en InfrastructureExtensions.
    /// </summary>
    public static IServiceCollection AgregarModulosExternosSimulados(this IServiceCollection services)
    {
        services.AddSingleton<IBancoDeSangreCliente, BancoDeSangreClienteSimulado>();
        services.AddSingleton<IFarmaciaCliente, FarmaciaClienteSimulado>();
        services.AddSingleton<IAlmacenCliente, AlmacenClienteSimulado>();

        // Los 4 como IModuloExterno (Scoped para convivir tanto con simulados como con clientes HTTP scoped).
        services.AddScoped<IModuloExterno>(sp => sp.GetRequiredService<IBancoDeSangreCliente>());
        services.AddScoped<IModuloExterno>(sp => sp.GetRequiredService<IFarmaciaCliente>());
        services.AddScoped<IModuloExterno>(sp => sp.GetRequiredService<IAlmacenCliente>());
        services.AddScoped<IModuloExterno>(sp => sp.GetRequiredService<IImagenologiaCliente>());

        return services;
    }
}
