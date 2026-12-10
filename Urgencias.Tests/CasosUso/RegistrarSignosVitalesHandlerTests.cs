using NSubstitute;
using Urgencias.Application.CasosUso.Triage.RegistrarSignosVitales;
using Urgencias.Application.Comun.Seguridad;
using Urgencias.Application.Repositorios;
using Urgencias.Domain.Constantes;
using Urgencias.Domain.Entidades;
using Urgencias.Domain.Enums;
using Xunit;

namespace Urgencias.Tests.CasosUso;

public sealed class RegistrarSignosVitalesHandlerTests
{
    private readonly IIngresoUrgenciasRepositorio _repo = Substitute.For<IIngresoUrgenciasRepositorio>();
    private readonly IUsuarioActual _usuario = Substitute.For<IUsuarioActual>();

    public RegistrarSignosVitalesHandlerTests()
    {
        _usuario.UsuarioId.Returns("enf-01");
        _usuario.Rol.Returns(RolesUrgencias.Enfermeria);
    }

    [Fact]
    public async Task Handle_SignosValidosEnIngresoActivo_GuardaEnHistorial()
    {
        var ingreso = new IngresoUrgencias
        {
            Folio = "URG-20261210-00000001",
            PacienteUuid = Guid.NewGuid(),
            Estado = EstadoIngresoUrgencias.EnEsperaDeTriage
        };

        _repo.ObtenerPorFolioAsync(ingreso.Folio, Arg.Any<CancellationToken>()).Returns(ingreso);

        var handler = new RegistrarSignosVitalesHandler(_repo, _usuario);

        var cmd = new RegistrarSignosVitalesCommand(
            ingreso.Folio,
            PresionSistolicaMmHg: 120,
            PresionDiastolicaMmHg: 80,
            FrecuenciaCardiacaLpm: 76,
            FrecuenciaRespiratoriaRpm: 16,
            TemperaturaCelsius: 36.8m,
            SaturacionOxigenoPorcentaje: 98,
            GlucosaMgDl: 105,
            EscalaDolorEva: 4,
            EscalaGlasgow: 15,
            Observaciones: "Paciente consciente y orientado");

        var resultado = await handler.Handle(cmd, CancellationToken.None);

        Assert.True(resultado.Exito);
        Assert.Equal(1, resultado.Valor!.TotalRegistrosSignos);
        Assert.Single(ingreso.SignosVitales);
        Assert.Equal("enf-01", ingreso.SignosVitales[0].RegistradoPor);

        await _repo.Received(1).ActualizarAsync(ingreso, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_IngresoEgresado_RechazaRegistro()
    {
        var ingreso = new IngresoUrgencias
        {
            Folio = "URG-20261210-00000002",
            Estado = EstadoIngresoUrgencias.Egresado
        };

        _repo.ObtenerPorFolioAsync(ingreso.Folio, Arg.Any<CancellationToken>()).Returns(ingreso);

        var handler = new RegistrarSignosVitalesHandler(_repo, _usuario);

        var resultado = await handler.Handle(
            new RegistrarSignosVitalesCommand(ingreso.Folio, 120, 80, 75, 16, 36.5m, 99, 95, 2, 15),
            CancellationToken.None);

        Assert.False(resultado.Exito);
        Assert.Equal("INGRESO_NO_ACTIVO", resultado.CodigoError);
    }

    [Theory]
    [InlineData(80, 120, 75, 16, 36.5, 98, 5, 15)]   // Diastólica mayor que sistólica
    [InlineData(120, 80, 350, 16, 36.5, 98, 5, 15)]  // FC imposible (>300)
    [InlineData(120, 80, 75, 95, 36.5, 98, 5, 15)]   // FR imposible (>80)
    [InlineData(120, 80, 75, 16, 49.0, 98, 5, 15)]   // Temperatura imposible (>45)
    [InlineData(120, 80, 75, 16, 36.5, 105, 5, 15)]  // SpO2 imposible (>100%)
    [InlineData(120, 80, 75, 16, 36.5, 98, 12, 15)]  // Dolor EVA imposible (>10)
    [InlineData(120, 80, 75, 16, 36.5, 98, 5, 2)]    // Glasgow imposible (<3)
    [InlineData(120, 80, 75, 16, 36.5, 98, 5, 16)]   // Glasgow imposible (>15)
    public void Validator_ValoresFisiologicamenteImposibles_FallaValidacion(
        int sistolica, int diastolica, int fc, int fr, double temp, int spo2, int dolor, int glasgow)
    {
        var validator = new RegistrarSignosVitalesValidator();

        var cmd = new RegistrarSignosVitalesCommand(
            "URG-20261210-00000001",
            sistolica,
            diastolica,
            fc,
            fr,
            (decimal)temp,
            spo2,
            100,
            dolor,
            glasgow);

        var resultado = validator.Validate(cmd);

        Assert.False(resultado.IsValid);
    }
}
