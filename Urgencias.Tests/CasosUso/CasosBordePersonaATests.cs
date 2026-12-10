using NSubstitute;
using Urgencias.Application.CasosUso.Recepcion.VincularPacienteNoIdentificado;
using Urgencias.Application.CasosUso.Triage.AsignarPacienteAConsultorio;
using Urgencias.Application.CasosUso.Triage.ClasificarPrioridad;
using Urgencias.Application.CasosUso.Triage.RegistrarSignosVitales;
using Urgencias.Application.Comun.Seguridad;
using Urgencias.Application.ModulosExternos;
using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Application.Repositorios;
using Urgencias.Domain.Constantes;
using Urgencias.Domain.Entidades;
using Urgencias.Domain.Enums;
using MediatR;
using Xunit;

namespace Urgencias.Tests.CasosUso;

public sealed class CasosBordePersonaATests
{
    [Fact]
    public async Task CU09_PrioridadRojo_AsignaReanimacionInclusoSiEstaSaturada()
    {
        var repo = Substitute.For<IIngresoUrgenciasRepositorio>();
        var ts = Substitute.For<ITrabajoSocialCliente>();

        var ingreso = new IngresoUrgencias
        {
            Folio = "URG-ROJO-1",
            PrioridadActual = PrioridadTriage.Rojo,
            Estado = EstadoIngresoUrgencias.EnEsperaDeTriage
        };

        repo.ObtenerPorFolioAsync(ingreso.Folio, Arg.Any<CancellationToken>()).Returns(ingreso);
        ts.ObtenerConsultoriosDisponiblesAsync(Arg.Any<CancellationToken>())
            .Returns([
                new ConsultorioDisponibleDto("CONS-REANIM", "Sala de Reanimación", "Choque", "MED-001", "Dra. Sofía", true, 1),
                new ConsultorioDisponibleDto("CONS-01", "Consultorio 1", "Urgencias Adultos", "MED-002", "Dr. Carlos", true, 3)
            ]);
        repo.ContarActivosPorConsultorioAsync(Arg.Any<CancellationToken>())
            .Returns(new Dictionary<string, int> { ["CONS-REANIM"] = 2, ["CONS-01"] = 0 });

        var handler = new AsignarPacienteAConsultorioHandler(repo, ts);
        var res = await handler.Handle(new AsignarPacienteAConsultorioCommand(ingreso.Folio), CancellationToken.None);

        Assert.True(res.Exito);
        Assert.Equal("CONS-REANIM", res.Valor!.ConsultorioId);
        Assert.Equal(EstadoIngresoUrgencias.EnEsperaDeAtencion, ingreso.Estado);
    }

    [Fact]
    public async Task CU09_ConsultorioPreferido_DisponibleNoDisponibleYSaturado()
    {
        var repo = Substitute.For<IIngresoUrgenciasRepositorio>();
        var ts = Substitute.For<ITrabajoSocialCliente>();

        var ingreso = new IngresoUrgencias
        {
            Folio = "URG-PREF-1",
            PrioridadActual = PrioridadTriage.Verde,
            Estado = EstadoIngresoUrgencias.EnEsperaDeAtencion
        };

        repo.ObtenerPorFolioAsync(ingreso.Folio, Arg.Any<CancellationToken>()).Returns(ingreso);
        ts.ObtenerConsultoriosDisponiblesAsync(Arg.Any<CancellationToken>())
            .Returns([
                new ConsultorioDisponibleDto("CONS-01", "Consultorio 1", "Adultos", "MED-1", "Dr. Uno", true, 1),
                new ConsultorioDisponibleDto("CONS-02", "Consultorio 2", "Adultos", "MED-2", "Dr. Dos", true, 2)
            ]);
        repo.ContarActivosPorConsultorioAsync(Arg.Any<CancellationToken>())
            .Returns(new Dictionary<string, int> { ["CONS-01"] = 1, ["CONS-02"] = 0 });

        var handler = new AsignarPacienteAConsultorioHandler(repo, ts);

        var noExiste = await handler.Handle(new AsignarPacienteAConsultorioCommand(ingreso.Folio, "CONS-99"), CancellationToken.None);
        Assert.Equal("CONSULTORIO_NO_DISPONIBLE", noExiste.CodigoError);

        var saturado = await handler.Handle(new AsignarPacienteAConsultorioCommand(ingreso.Folio, "CONS-01"), CancellationToken.None);
        Assert.Equal("CONSULTORIO_SATURADO", saturado.CodigoError);

        var ok = await handler.Handle(new AsignarPacienteAConsultorioCommand(ingreso.Folio, "CONS-02"), CancellationToken.None);
        Assert.True(ok.Exito);
        Assert.Equal("CONS-02", ok.Valor!.ConsultorioId);
    }

    [Fact]
    public async Task CU08_PrioridadRojoSinSalaReanimacionEnCatalogo_UsaRespaldoOperativo()
    {
        var repo = Substitute.For<IIngresoUrgenciasRepositorio>();
        var ts = Substitute.For<ITrabajoSocialCliente>();
        var usuario = Substitute.For<IUsuarioActual>();
        usuario.UsuarioId.Returns("med-01");
        usuario.Rol.Returns(RolesUrgencias.Medico);

        var ingreso = new IngresoUrgencias { Folio = "URG-ROJO-RESPALDO", Estado = EstadoIngresoUrgencias.EnEsperaDeTriage };
        repo.ObtenerPorFolioAsync(ingreso.Folio, Arg.Any<CancellationToken>()).Returns(ingreso);
        ts.ObtenerConsultoriosDisponiblesAsync(Arg.Any<CancellationToken>()).Returns([]);

        var handler = new ClasificarPrioridadHandler(repo, ts, usuario);
        var res = await handler.Handle(new ClasificarPrioridadCommand(ingreso.Folio, PrioridadTriage.Rojo, "Paro"), CancellationToken.None);

        Assert.True(res.Exito);
        Assert.True(res.Valor!.AlertaRojaActiva);
        Assert.Equal("REANIMACION", res.Valor.ConsultorioAsignadoId);
    }

    [Fact]
    public async Task CU07_Y_CU08_FolioInexistenteOEgresado_RetornanCodigoEsperado()
    {
        var repo = Substitute.For<IIngresoUrgenciasRepositorio>();
        var ts = Substitute.For<ITrabajoSocialCliente>();
        var usuario = Substitute.For<IUsuarioActual>();
        usuario.UsuarioId.Returns("enf-01");

        repo.ObtenerPorFolioAsync("NO-EXISTE", Arg.Any<CancellationToken>()).Returns((IngresoUrgencias?)null);
        repo.ObtenerPorFolioAsync("EGRESADO", Arg.Any<CancellationToken>())
            .Returns(new IngresoUrgencias { Folio = "EGRESADO", Estado = EstadoIngresoUrgencias.Egresado });

        var signosHandler = new RegistrarSignosVitalesHandler(repo, usuario);
        var s1 = await signosHandler.Handle(new RegistrarSignosVitalesCommand("NO-EXISTE", 120, 80, 75, 16, 36.5m, 98, 95, 2, 15), CancellationToken.None);
        Assert.Equal("FOLIO_NO_ENCONTRADO", s1.CodigoError);

        var triageHandler = new ClasificarPrioridadHandler(repo, ts, usuario);
        var t1 = await triageHandler.Handle(new ClasificarPrioridadCommand("NO-EXISTE", PrioridadTriage.Verde, "Leve"), CancellationToken.None);
        var t2 = await triageHandler.Handle(new ClasificarPrioridadCommand("EGRESADO", PrioridadTriage.Verde, "Leve"), CancellationToken.None);
        Assert.Equal("FOLIO_NO_ENCONTRADO", t1.CodigoError);
        Assert.Equal("INGRESO_NO_ACTIVO", t2.CodigoError);
    }

    [Fact]
    public async Task CU05_DuplicadoYNoEncontradoEnExpediente_RetornanErrorDeNegocio()
    {
        var repo = Substitute.For<IIngresoUrgenciasRepositorio>();
        var expediente = Substitute.For<IExpedienteClinicoCliente>();
        var sender = Substitute.For<ISender>();

        var ingreso = new IngresoUrgencias { Folio = "PROV-1", PacienteUuid = Guid.NewGuid(), EsNoIdentificado = true, Estado = EstadoIngresoUrgencias.EnEsperaDeTriage };
        repo.ObtenerPorFolioAsync("PROV-1", Arg.Any<CancellationToken>()).Returns(ingreso);

        var uuidDuplicado = Guid.NewGuid();
        repo.ExisteIngresoActivoPorPacienteAsync(uuidDuplicado, Arg.Any<CancellationToken>()).Returns(true);

        var handler = new VincularPacienteNoIdentificadoHandler(repo, expediente, sender);

        var rDup = await handler.Handle(new VincularPacienteNoIdentificadoCommand("PROV-1", uuidDuplicado, TipoDerechohabiente.Trabajador), CancellationToken.None);
        Assert.Equal("INGRESO_ACTIVO_DUPLICADO", rDup.CodigoError);

        var uuidSinExp = Guid.NewGuid();
        repo.ExisteIngresoActivoPorPacienteAsync(uuidSinExp, Arg.Any<CancellationToken>()).Returns(false);
        expediente.BuscarPacientePorUuidAsync(uuidSinExp, Arg.Any<CancellationToken>()).Returns((ExpedientePacienteDto?)null);

        var rSinExp = await handler.Handle(new VincularPacienteNoIdentificadoCommand("PROV-1", uuidSinExp, TipoDerechohabiente.Trabajador), CancellationToken.None);
        Assert.Equal("PACIENTE_NO_ENCONTRADO_EN_EXPEDIENTE", rSinExp.CodigoError);
    }
}
