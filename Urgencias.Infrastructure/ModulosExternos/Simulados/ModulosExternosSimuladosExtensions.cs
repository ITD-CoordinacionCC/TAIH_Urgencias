using Microsoft.Extensions.DependencyInjection;
using Urgencias.Application.ModulosExternos;

namespace Urgencias.Infrastructure.ModulosExternos.Simulados;

public static class ModulosExternosSimuladosExtensions
{
    /// <summary>
    /// Registra los 4 clientes simulados. Cuando existan las APIs reales,
    /// se cambia esta llamada por la de los clientes HTTP y los handlers no se tocan.
    /// </summary>
    public static IServiceCollection AgregarModulosExternosSimulados(this IServiceCollection services)
    {
        services.AddSingleton<IBancoDeSangreCliente, BancoDeSangreClienteSimulado>();
        services.AddSingleton<IFarmaciaCliente, FarmaciaClienteSimulado>();
        services.AddSingleton<IAlmacenCliente, AlmacenClienteSimulado>();
        services.AddSingleton<IImagenologiaCliente, ImagenologiaClienteSimulado>();

        // Los mismos 4 como IModuloExterno, para que CU23 los reciba todos juntos.
        services.AddSingleton<IModuloExterno>(sp => sp.GetRequiredService<IBancoDeSangreCliente>());
        services.AddSingleton<IModuloExterno>(sp => sp.GetRequiredService<IFarmaciaCliente>());
        services.AddSingleton<IModuloExterno>(sp => sp.GetRequiredService<IAlmacenCliente>());
        services.AddSingleton<IModuloExterno>(sp => sp.GetRequiredService<IImagenologiaCliente>());

        return services;
    }
}
