using Urgencias.Application.CasosUso.Consultorios.ConsultarConsultoriosDisponibles;
using Urgencias.Infrastructure.ModulosExternos.Simulados;
using Xunit;

namespace Urgencias.Tests.CasosUso;

public sealed class ConsultarConsultoriosDisponiblesHandlerTests
{
    [Fact]
    public async Task Handle_SinFiltro_RetornaSoloConsultoriosDisponiblesConMedico()
    {
        var cliente = new TrabajoSocialClienteSimulado();
        var handler = new ConsultarConsultoriosDisponiblesHandler(cliente);

        var resultado = await handler.Handle(new ConsultarConsultoriosDisponiblesQuery(), CancellationToken.None);

        Assert.True(resultado.Exito);
        Assert.NotNull(resultado.Valor);
        Assert.NotEmpty(resultado.Valor);
        Assert.All(resultado.Valor, c =>
        {
            Assert.True(c.Disponible);
            Assert.False(string.IsNullOrWhiteSpace(c.NombreMedico));
        });
    }

    [Fact]
    public async Task Handle_ConFiltroDeArea_RetornaSoloConsultoriosDeEsaArea()
    {
        var cliente = new TrabajoSocialClienteSimulado();
        var handler = new ConsultarConsultoriosDisponiblesHandler(cliente);

        var resultado = await handler.Handle(new ConsultarConsultoriosDisponiblesQuery("Pediatría"), CancellationToken.None);

        Assert.True(resultado.Exito);
        Assert.NotNull(resultado.Valor);
        Assert.Single(resultado.Valor);
        Assert.Equal("CONS-03", resultado.Valor[0].ConsultorioId);
    }
}
