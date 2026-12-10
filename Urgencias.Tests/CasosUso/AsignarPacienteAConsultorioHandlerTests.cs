using NSubstitute;
using Urgencias.Application.CasosUso.Triage.AsignarPacienteAConsultorio;
using Urgencias.Application.ModulosExternos;
using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Application.Repositorios;
using Urgencias.Domain.Entidades;
using Urgencias.Domain.Enums;
using Xunit;

namespace Urgencias.Tests.CasosUso;

public sealed class AsignarPacienteAConsultorioHandlerTests
{
    private readonly IIngresoUrgenciasRepositorio _repo = Substitute.For<IIngresoUrgenciasRepositorio>();
    private readonly ITrabajoSocialCliente _trabajoSocial = Substitute.For<ITrabajoSocialCliente>();

    [Fact]
    public async Task Handle_AsignacionAutomaticaNoRojo_EligeConsultorioGeneralConMenorSaturacionYReservaChoque()
    {
        var ingreso = new IngresoUrgencias
        {
            Folio = "URG-20261210-20000001",
            PrioridadActual = PrioridadTriage.Amarillo,
            Estado = EstadoIngresoUrgencias.EnEsperaDeAtencion
        };

        _repo.ObtenerPorFolioAsync(ingreso.Folio, Arg.Any<CancellationToken>()).Returns(ingreso);
        _trabajoSocial.ObtenerConsultoriosDisponiblesAsync(Arg.Any<CancellationToken>())
            .Returns([
                new ConsultorioDisponibleDto("CONS-REANIM", "Sala de Reanimación", "Choque", "MED-001", "Dra. Sofía", true, 2),
                new ConsultorioDisponibleDto("CONS-01", "Consultorio 1", "Urgencias Adultos", "MED-002", "Dr. Carlos", true, 3),
                new ConsultorioDisponibleDto("CONS-02", "Consultorio 2", "Urgencias Adultos", "MED-003", "Dra. Laura", true, 3)
            ]);

        _repo.ContarActivosPorConsultorioAsync(Arg.Any<CancellationToken>())
            .Returns(new Dictionary<string, int>
            {
                ["CONS-REANIM"] = 0, // Libre, pero debe reservarse para Rojo
                ["CONS-01"] = 2,     // 66.7% saturado
                ["CONS-02"] = 1      // 33.3% saturado -> debe elegir este
            });

        var handler = new AsignarPacienteAConsultorioHandler(_repo, _trabajoSocial);

        var resultado = await handler.Handle(new AsignarPacienteAConsultorioCommand(ingreso.Folio), CancellationToken.None);

        Assert.True(resultado.Exito);
        Assert.Equal("CONS-02", resultado.Valor!.ConsultorioId);
        Assert.Equal("Dra. Laura", resultado.Valor.NombreMedico);
        Assert.Equal(2, resultado.Valor.PacientesActivosEnConsultorio);
        await _repo.Received(1).ActualizarAsync(ingreso, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_SinClasificacionDeTriagePrevia_RechazaAsignacion()
    {
        var ingreso = new IngresoUrgencias
        {
            Folio = "URG-20261210-20000002",
            PrioridadActual = null,
            Estado = EstadoIngresoUrgencias.EnEsperaDeTriage
        };

        _repo.ObtenerPorFolioAsync(ingreso.Folio, Arg.Any<CancellationToken>()).Returns(ingreso);

        var handler = new AsignarPacienteAConsultorioHandler(_repo, _trabajoSocial);

        var resultado = await handler.Handle(new AsignarPacienteAConsultorioCommand(ingreso.Folio), CancellationToken.None);

        Assert.False(resultado.Exito);
        Assert.Equal("SIN_CLASIFICACION_TRIAGE", resultado.CodigoError);
    }

    [Fact]
    public async Task Handle_TodosLosConsultoriosGeneralesSaturados_RechazaParaNoRojo()
    {
        var ingreso = new IngresoUrgencias
        {
            Folio = "URG-20261210-20000003",
            PrioridadActual = PrioridadTriage.Verde,
            Estado = EstadoIngresoUrgencias.EnEsperaDeAtencion
        };

        _repo.ObtenerPorFolioAsync(ingreso.Folio, Arg.Any<CancellationToken>()).Returns(ingreso);
        _trabajoSocial.ObtenerConsultoriosDisponiblesAsync(Arg.Any<CancellationToken>())
            .Returns([
                new ConsultorioDisponibleDto("CONS-01", "Consultorio 1", "Urgencias Adultos", "MED-002", "Dr. Carlos", true, 2)
            ]);
        _repo.ContarActivosPorConsultorioAsync(Arg.Any<CancellationToken>())
            .Returns(new Dictionary<string, int> { ["CONS-01"] = 2 });

        var handler = new AsignarPacienteAConsultorioHandler(_repo, _trabajoSocial);

        var resultado = await handler.Handle(new AsignarPacienteAConsultorioCommand(ingreso.Folio), CancellationToken.None);

        Assert.False(resultado.Exito);
        Assert.Equal("TODOS_LOS_CONSULTORIOS_SATURADOS", resultado.CodigoError);
    }
}
