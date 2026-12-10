using NSubstitute;
using Urgencias.Application.CasosUso.Triage.ConsultarTableroEspera;
using Urgencias.Application.Repositorios;
using Urgencias.Domain.Entidades;
using Urgencias.Domain.Enums;
using Xunit;

namespace Urgencias.Tests.CasosUso;

public sealed class ConsultarTableroEsperaHandlerTests
{
    private sealed class FakeTimeProvider : TimeProvider
    {
        private readonly DateTimeOffset _ahora;
        public FakeTimeProvider(DateTimeOffset ahora) => _ahora = ahora;
        public override DateTimeOffset GetUtcNow() => _ahora;
    }

    [Fact]
    public async Task Handle_OrdenaPorGravedadYLuegoPorMayorTiempoDeEspera()
    {
        var ahora = new DateTimeOffset(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);
        var repo = Substitute.For<IIngresoUrgenciasRepositorio>();

        repo.ListarActivosAsync(null, Arg.Any<CancellationToken>())
            .Returns([
                new IngresoUrgencias { Folio = "URG-SIN-TRIAGE", NombrePaciente = "Sin Triage", PrioridadActual = null, Estado = EstadoIngresoUrgencias.EnEsperaDeTriage, HoraLlegadaUtc = ahora.AddMinutes(-90) },
                new IngresoUrgencias { Folio = "URG-AMARILLO-NUEVO", NombrePaciente = "Amarillo Nuevo", PrioridadActual = PrioridadTriage.Amarillo, Estado = EstadoIngresoUrgencias.EnEsperaDeAtencion, HoraLlegadaUtc = ahora.AddMinutes(-15) },
                new IngresoUrgencias { Folio = "URG-ROJO", NombrePaciente = "Paciente Rojo", PrioridadActual = PrioridadTriage.Rojo, AlertaRojaActiva = true, Estado = EstadoIngresoUrgencias.EnAtencion, HoraLlegadaUtc = ahora.AddMinutes(-5) },
                new IngresoUrgencias { Folio = "URG-AMARILLO-VIEJO", NombrePaciente = "Amarillo Viejo", PrioridadActual = PrioridadTriage.Amarillo, Estado = EstadoIngresoUrgencias.EnEsperaDeAtencion, HoraLlegadaUtc = ahora.AddMinutes(-50) }
            ]);

        var handler = new ConsultarTableroEsperaHandler(repo, new FakeTimeProvider(ahora));

        var resultado = await handler.Handle(new ConsultarTableroEsperaQuery(), CancellationToken.None);

        Assert.True(resultado.Exito);
        var foliosOrdenados = resultado.Valor!.Select(p => p.Folio).ToList();

        Assert.Equal(
            ["URG-ROJO", "URG-AMARILLO-VIEJO", "URG-AMARILLO-NUEVO", "URG-SIN-TRIAGE"],
            foliosOrdenados);

        Assert.Equal(5, resultado.Valor![0].MinutosEspera);
        Assert.Equal(50, resultado.Valor![1].MinutosEspera);
        Assert.Equal("En espera de atención", resultado.Valor![1].EstadoDescripcion);
    }

    [Fact]
    public void Validator_EstadoEgresadoEnTableroEspera_FallaValidacion()
    {
        var validator = new ConsultarTableroEsperaValidator();

        var resultado = validator.Validate(new ConsultarTableroEsperaQuery(EstadoIngresoUrgencias.Egresado));

        Assert.False(resultado.IsValid);
    }
}
