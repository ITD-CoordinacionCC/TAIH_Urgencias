using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MongoDB.Driver;
using Urgencias.Application.ModulosExternos;
using Urgencias.Application.Repositorios;
using Urgencias.Domain.Enums;
using Urgencias.Infrastructure.ModulosExternos.Http;
using Urgencias.Infrastructure.ModulosExternos.Simulados;
using Urgencias.Infrastructure.Persistencia;
using Urgencias.Infrastructure.Persistencia.Repositorios;

namespace Urgencias.Infrastructure;

public static class InfrastructureExtensions
{
    /// <summary>
    /// Registra MongoDB (replica set con separación Primary / SecondaryPreferred),
    /// colección común "solicitudes_externas", infraestructura HTTP saliente (tokens + 5s timeout)
    /// y clientes simulados de módulos externos.
    /// </summary>
    public static IServiceCollection AgregarInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.Configure<MongoOpciones>(configuration.GetSection(MongoOpciones.Seccion));
        services.Configure<OpcionesModulosExternos>(configuration.GetSection(OpcionesModulosExternos.Seccion));

        services.AddSingleton<IMongoClient>(sp =>
        {
            var opciones = sp.GetRequiredService<IOptions<MongoOpciones>>().Value;
            var settings = MongoClientSettings.FromConnectionString(opciones.ConnectionString);
            settings.ConnectTimeout = TimeSpan.FromSeconds(5);
            settings.ServerSelectionTimeout = TimeSpan.FromSeconds(5);
            return new MongoClient(settings);
        });

        services.AddSingleton<UrgenciasMongoContext>();

        // Repositorios MongoDB (Persona A + pieza común solicitudes_externas + bandeja CU30)
        services.AddScoped<IValidacionDerechohabienciaRepositorio, ValidacionDerechohabienciaRepositorio>();
        services.AddScoped<INotificacionTrabajoSocialRepositorio, NotificacionTrabajoSocialRepositorio>();
        services.AddScoped<ISolicitudExternaRepositorio, SolicitudExternaRepositorio>();
        services.AddScoped<IIngresoUrgenciasRepositorio, IngresoUrgenciasRepositorio>();
        services.AddScoped<IReferenciaExternaRepositorio, ReferenciaExternaRepositorio>();
        // Repositorios: escrituras clínicas atómicas (CU11+) y catálogo CIE-10 (CU13)
        services.AddScoped<IRegistroClinicoRepositorio, RegistroClinicoRepositorio>();
        services.AddScoped<ICatalogoCie10Repositorio, CatalogoCie10Repositorio>();
        // Requisiciones de insumos a Almacén (CU21)
        services.AddScoped<IRequisicionInsumosRepositorio, RequisicionInsumosRepositorio>();

        // Infraestructura HTTP base para clientes reales de módulos externos (tokens + timeout 5s)
        services.AddHttpClient(GestorTokenModuloExterno.NombreHttpClientTokens, client =>
        {
            client.Timeout = TimeSpan.FromSeconds(5);
        });

        services.AddHttpClient(ClienteModuloExternoHttpBase.NombreHttpClientSalida, client =>
        {
            // El timeout por intento (máx. 5s) se controla con CancellationTokenSource en ClienteModuloExternoHttpBase.
            client.Timeout = TimeSpan.FromSeconds(10);
        });

        services.AddSingleton<IGestorTokenModuloExterno, GestorTokenModuloExterno>();

        // Clientes de módulos externos: selección simulado vs HTTP real por configuración (CONTRATO-HOSPITAL.md)
        var usarSimulados = configuration.GetValue<bool?>($"{OpcionesModulosExternos.Seccion}:UsarSimulados") ?? true;

        services.AgregarModulosExternosSimulados();

        if (usarSimulados)
        {
            services.AddSingleton<ITrabajoSocialCliente, TrabajoSocialClienteSimulado>();
            services.AddSingleton<IExpedienteClinicoCliente, ExpedienteClinicoClienteSimulado>();
            services.AddSingleton<IQuirofanoCliente, QuirofanoClienteSimulado>();
            services.AddSingleton<IPisoHospitalarioCliente, PisoHospitalarioClienteSimulado>();
            services.AddSingleton<IImagenologiaCliente, ImagenologiaClienteSimulado>();
            services.AddSingleton<IExpedienteReportesCliente, ExpedienteReportesClienteSimulado>();
            services.AddSingleton<IAlmacenAlertasCliente, AlmacenAlertasClienteSimulado>();
        }
        else
        {
            services.AddScoped<ITrabajoSocialCliente, TrabajoSocialClienteHttp>();
            services.AddScoped<IExpedienteClinicoCliente, ExpedienteClinicoClienteHttp>();
            services.AddScoped<IQuirofanoCliente, QuirofanoClienteHttp>();
            services.AddScoped<IPisoHospitalarioCliente, PisoHospitalarioClienteHttp>();
            services.AddScoped<IImagenologiaCliente, ImagenologiaClienteHttp>();
            services.AddScoped<IExpedienteReportesCliente, ExpedienteReportesClienteHttp>();
            services.AddScoped<IAlmacenAlertasCliente, AlmacenAlertasClienteHttp>();
        }

        // Interruptor por módulo (Persona C; Quirófano, Piso, Expediente y alertas de Almacén): aunque UsarSimulados=true, un módulo que ya tiene URL
        // se puede conectar de verdad con ModulosExternos__Modulos__<Modulo>__UsarHttp=true.
        // Así se integra un equipo a la vez sin romper los que aún no publican su API.
        if (usarSimulados)
        {
            if (UsarHttp(configuration, nameof(DepartamentoExterno.Quirofano)))
            {
                services.AddScoped<IQuirofanoCliente, QuirofanoClienteHttp>();
            }

            if (UsarHttp(configuration, nameof(DepartamentoExterno.PisoHospitalario)))
            {
                services.AddScoped<IPisoHospitalarioCliente, PisoHospitalarioClienteHttp>();
            }

            if (UsarHttp(configuration, nameof(DepartamentoExterno.ExpedienteClinico)))
            {
                services.AddScoped<IExpedienteReportesCliente, ExpedienteReportesClienteHttp>();
            }

            if (UsarHttp(configuration, nameof(DepartamentoExterno.Almacen)))
            {
                services.AddScoped<IAlmacenAlertasCliente, AlmacenAlertasClienteHttp>();
            }
        }

        return services;
    }

    private static bool UsarHttp(IConfiguration configuration, string modulo) =>
        configuration.GetValue<bool>($"{OpcionesModulosExternos.Seccion}:Modulos:{modulo}:UsarHttp");
}
