using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Urgencias.Application.ModulosExternos;
using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Infrastructure;
using Urgencias.Infrastructure.ModulosExternos.Http;
using Urgencias.Infrastructure.ModulosExternos.Simulados;
using Xunit;

namespace Urgencias.Tests.Infraestructura;

public sealed class ExpedienteClinicoClienteSimuladoTests
{
    [Fact]
    public async Task BuscarPacientePorUuid_PrefijoCeros_DevuelveNull()
    {
        var cliente = new ExpedienteClinicoClienteSimulado();
        var uuidInexistente = Guid.Parse("00000000-1111-2222-3333-444444444444");

        var paciente = await cliente.BuscarPacientePorUuidAsync(uuidInexistente);

        Assert.Null(paciente);
    }

    [Fact]
    public async Task BuscarPacientePorUuid_Prefijo22222222_IncluyeEdadEmbarazoYAlergiasParaCU18YCU24()
    {
        var cliente = new ExpedienteClinicoClienteSimulado();
        var uuid = Guid.Parse("22222222-1111-2222-3333-444444444444");

        var paciente = await cliente.BuscarPacientePorUuidAsync(uuid);

        Assert.NotNull(paciente);
        Assert.Equal(28, paciente.EdadAnios);
        Assert.True(paciente.EstaEmbarazada);
        Assert.Contains("Penicilina", paciente.Alergias);
        Assert.NotEmpty(paciente.AntecedentesCronicos);
    }

    [Fact]
    public async Task RegistrarYVincularPacienteProvisional_GeneraUuidValidoYVincularAcepta()
    {
        var cliente = new ExpedienteClinicoClienteSimulado();

        var uuidProvisional = await cliente.RegistrarPacienteProvisionalAsync(
            new SolicitudPacienteProvisional("PROV-001", "Masculino aprox 40 años", "M", 40));

        Assert.NotEqual(Guid.Empty, uuidProvisional);

        var vinculado = await cliente.VincularPacienteProvisionalAsync(uuidProvisional, Guid.NewGuid());
        Assert.True(vinculado);
    }

    [Fact]
    public async Task ObtenerAlergiasYPerfilesSimulados_RetornanDatosEsperadosParaCU11YCU18()
    {
        var expediente = new ExpedienteClinicoClienteSimulado();
        var alergias33 = await expediente.ObtenerAlergiasAsync(Guid.Parse("33333333-1111-2222-3333-444444444444"));
        var alergiasDefault = await expediente.ObtenerAlergiasAsync(Guid.NewGuid());
        var alergiasVacio = await expediente.ObtenerAlergiasAsync(Guid.Empty);

        Assert.Contains("AINEs", alergias33);
        Assert.Empty(alergiasDefault);
        Assert.Empty(alergiasVacio);

        var ts = new TrabajoSocialClienteSimulado();
        var noReg = await ts.ValidarDerechohabienciaAsync(Guid.Parse("00000000-1111-2222-3333-444444444444"));
        var vencido = await ts.ValidarDerechohabienciaAsync(Guid.Parse("11111111-1111-2222-3333-444444444444"));
        var vigente = await ts.ValidarDerechohabienciaAsync(Guid.NewGuid());

        Assert.Equal(Urgencias.Domain.Enums.EstadoDerechohabiencia.NoRegistrado, noReg.Estado);
        Assert.Equal(Urgencias.Domain.Enums.EstadoDerechohabiencia.Vencido, vencido.Estado);
        Assert.Equal(Urgencias.Domain.Enums.EstadoDerechohabiencia.Vigente, vigente.Estado);
    }

    [Theory]
    [InlineData(true, typeof(TrabajoSocialClienteSimulado), typeof(ExpedienteClinicoClienteSimulado))]
    [InlineData(false, typeof(TrabajoSocialClienteHttp), typeof(ExpedienteClinicoClienteHttp))]
    public void AgregarInfrastructure_EligeSimuladoOHttpSegunConfiguracion(
        bool usarSimulados,
        Type tipoTrabajoSocialEsperado,
        Type tipoExpedienteEsperado)
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ModulosExternos:UsarSimulados"] = usarSimulados.ToString(),
                ["MongoDb:ConnectionString"] = "mongodb://127.0.0.1:27017/?directConnection=true"
            })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AgregarInfrastructure(config);

        using var sp = services.BuildServiceProvider();
        using var scope = sp.CreateScope();

        Assert.IsType(tipoTrabajoSocialEsperado, scope.ServiceProvider.GetRequiredService<ITrabajoSocialCliente>());
        Assert.IsType(tipoExpedienteEsperado, scope.ServiceProvider.GetRequiredService<IExpedienteClinicoCliente>());
    }
}
