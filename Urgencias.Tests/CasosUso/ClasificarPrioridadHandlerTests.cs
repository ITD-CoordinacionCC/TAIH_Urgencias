using NSubstitute;
using Urgencias.Application.CasosUso.Triage.ClasificarPrioridad;
using Urgencias.Application.Comun.Seguridad;
using Urgencias.Application.ModulosExternos;
using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Application.Repositorios;
using Urgencias.Domain.Constantes;
using Urgencias.Domain.Entidades;
using Urgencias.Domain.Enums;
using Xunit;

namespace Urgencias.Tests.CasosUso;

public sealed class ClasificarPrioridadHandlerTests
{
    private readonly IIngresoUrgenciasRepositorio _repo = Substitute.For<IIngresoUrgenciasRepositorio>();
    private readonly ITrabajoSocialCliente _trabajoSocial = Substitute.For<ITrabajoSocialCliente>();
    private readonly IUsuarioActual _usuario = Substitute.For<IUsuarioActual>();

    public ClasificarPrioridadHandlerTests()
    {
        _usuario.UsuarioId.Returns("enf-01");
        _usuario.Rol.Returns(RolesUrgencias.Enfermeria);
    }

    [Fact]
    public async Task Handle_ClasificarYReclasificar_GeneraUidTriageUnicoYConservaHistorial()
    {
        var ingreso = new IngresoUrgencias
        {
            Folio = "URG-20261210-10000001",
            PacienteUuid = Guid.NewGuid(),
            Estado = EstadoIngresoUrgencias.EnEsperaDeTriage
        };

        _repo.ObtenerPorFolioAsync(ingreso.Folio, Arg.Any<CancellationToken>()).Returns(ingreso);

        var handler = new ClasificarPrioridadHandler(_repo, _trabajoSocial, _usuario);

        // 1. Primera clasificación (Amarillo)
        var r1 = await handler.Handle(
            new ClasificarPrioridadCommand(ingreso.Folio, PrioridadTriage.Amarillo, "Fractura cerrada de radio"),
            CancellationToken.None);

        Assert.True(r1.Exito);
        Assert.NotEqual(Guid.Empty, r1.Valor!.UidTriage);
        Assert.False(r1.Valor.EsReclasificacion);
        Assert.Null(r1.Valor.PrioridadAnterior);
        Assert.False(r1.Valor.AlertaRojaActiva);
        Assert.Equal(EstadoIngresoUrgencias.EnEsperaDeAtencion, r1.Valor.Estado);

        // 2. Reclasificación posterior (Naranja) -> mismo caso de uso, nuevo UidTriage, historial completo
        var r2 = await handler.Handle(
            new ClasificarPrioridadCommand(ingreso.Folio, PrioridadTriage.Naranja, "Deterioro hemodinámico"),
            CancellationToken.None);

        Assert.True(r2.Exito);
        Assert.NotEqual(Guid.Empty, r2.Valor!.UidTriage);
        Assert.NotEqual(r1.Valor.UidTriage, r2.Valor.UidTriage);
        Assert.True(r2.Valor.EsReclasificacion);
        Assert.Equal(PrioridadTriage.Amarillo, r2.Valor.PrioridadAnterior);
        Assert.Equal(2, r2.Valor.TotalClasificaciones);
        Assert.Equal(r2.Valor.UidTriage, ingreso.UidTriageActual);
    }

    [Fact]
    public async Task Handle_PrioridadRojo_ActivaAlertaRojaYPasaAutomaticamenteAReanimacion()
    {
        var ingreso = new IngresoUrgencias
        {
            Folio = "URG-20261210-10000002",
            PacienteUuid = Guid.NewGuid(),
            Estado = EstadoIngresoUrgencias.EnEsperaDeTriage
        };

        _repo.ObtenerPorFolioAsync(ingreso.Folio, Arg.Any<CancellationToken>()).Returns(ingreso);
        _trabajoSocial.ObtenerConsultoriosDisponiblesAsync(Arg.Any<CancellationToken>())
            .Returns([
                new ConsultorioDisponibleDto("CONS-REANIM", "Sala de Reanimación", "Choque", "MED-001", "Dra. Sofía Herrera", true, 2),
                new ConsultorioDisponibleDto("CONS-01", "Consultorio 1", "Urgencias Adultos", "MED-002", "Dr. Carlos Mendoza", true, 3)
            ]);

        var handler = new ClasificarPrioridadHandler(_repo, _trabajoSocial, _usuario);

        var resultado = await handler.Handle(
            new ClasificarPrioridadCommand(ingreso.Folio, PrioridadTriage.Rojo, "Paro cardiorrespiratorio"),
            CancellationToken.None);

        Assert.True(resultado.Exito);
        Assert.True(resultado.Valor!.AlertaRojaActiva);
        Assert.Equal("CONS-REANIM", resultado.Valor.ConsultorioAsignadoId);
        Assert.Equal("Sala de Reanimación", resultado.Valor.ConsultorioAsignadoNombre);
        Assert.Equal("Dra. Sofía Herrera", resultado.Valor.MedicoAsignadoNombre);
        Assert.NotEqual(Guid.Empty, resultado.Valor.UidTriage);
    }
}
