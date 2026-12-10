using MediatR;
using NSubstitute;
using Urgencias.Application.CasosUso.Recepcion.NotificarTrabajoSocial;
using Urgencias.Application.CasosUso.Recepcion.RegistrarIngresoUrgencias;
using Urgencias.Application.Comun;
using Urgencias.Application.Comun.Seguridad;
using Urgencias.Application.ModulosExternos;
using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Application.Repositorios;
using Urgencias.Domain.Constantes;
using Urgencias.Domain.Entidades;
using Urgencias.Domain.Enums;
using Xunit;

namespace Urgencias.Tests.CasosUso;

public sealed class RegistrarIngresoUrgenciasHandlerTests
{
    private readonly IIngresoUrgenciasRepositorio _ingresoRepo = Substitute.For<IIngresoUrgenciasRepositorio>();
    private readonly IValidacionDerechohabienciaRepositorio _validacionRepo = Substitute.For<IValidacionDerechohabienciaRepositorio>();
    private readonly IExpedienteClinicoCliente _expediente = Substitute.For<IExpedienteClinicoCliente>();
    private readonly IUsuarioActual _usuario = Substitute.For<IUsuarioActual>();
    private readonly ISender _sender = Substitute.For<ISender>();

    public RegistrarIngresoUrgenciasHandlerTests()
    {
        _usuario.EstaAutenticado.Returns(true);
        _usuario.UsuarioId.Returns("rec-01");
        _usuario.Rol.Returns(RolesUrgencias.Recepcionista);
    }

    [Fact]
    public async Task Handle_IngresoValidoConResponsable_GuardaIngresoConEdadYEmbarazoParaCU24()
    {
        var pacienteId = Guid.NewGuid();
        _ingresoRepo.ExisteIngresoActivoPorPacienteAsync(pacienteId, Arg.Any<CancellationToken>()).Returns(false);
        _validacionRepo.ObtenerUltimaPorPacienteAsync(pacienteId, Arg.Any<CancellationToken>())
            .Returns(new ValidacionDerechohabiencia { PacienteUuid = pacienteId, Estado = EstadoDerechohabiencia.Vigente });
        _expediente.BuscarPacientePorUuidAsync(pacienteId, Arg.Any<CancellationToken>())
            .Returns(new ExpedientePacienteDto(
                pacienteId, "Ana López", new DateOnly(1998, 5, 10), 28, "F", true,
                GrupoSanguineo.O, FactorRh.Negativo, ["Penicilina"], []));

        var handler = new RegistrarIngresoUrgenciasHandler(_ingresoRepo, _validacionRepo, _expediente, _usuario, _sender);

        var cmd = new RegistrarIngresoUrgenciasCommand(
            pacienteId,
            "Dolor abdominal agudo",
            FormaLlegada.PropioPie,
            TipoDerechohabiente.Trabajador,
            ResponsableNombre: "Carlos López",
            ResponsableTelefono: "5512345678",
            ResponsableParentesco: "Esposo");

        var resultado = await handler.Handle(cmd, CancellationToken.None);

        Assert.True(resultado.Exito);
        Assert.NotNull(resultado.Valor);
        Assert.StartsWith("URG-", resultado.Valor.Folio);
        Assert.Equal("Ana López", resultado.Valor.NombrePaciente);
        Assert.Equal(28, resultado.Valor.EdadPacienteAnios);
        Assert.True(resultado.Valor.EstaEmbarazada);
        Assert.Equal(EstadoIngresoUrgencias.EnEsperaDeTriage, resultado.Valor.Estado);
        Assert.Null(resultado.Valor.FolioNotificacionSinResponsable);

        await _ingresoRepo.Received(1).GuardarAsync(
            Arg.Is<IngresoUrgencias>(i =>
                i.PacienteUuid == pacienteId &&
                i.EdadPacienteAnios == 28 &&
                i.EstaEmbarazada == true &&
                i.ResponsableNombre == "Carlos López"),
            Arg.Any<CancellationToken>());

        await _sender.DidNotReceive().Send(Arg.Any<NotificarTrabajoSocialCommand>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_SinResponsable_DisparaNotificacionCU06ATrabajoSocial()
    {
        var pacienteId = Guid.NewGuid();
        _ingresoRepo.ExisteIngresoActivoPorPacienteAsync(pacienteId, Arg.Any<CancellationToken>()).Returns(false);
        _validacionRepo.ObtenerUltimaPorPacienteAsync(pacienteId, Arg.Any<CancellationToken>())
            .Returns(new ValidacionDerechohabiencia { PacienteUuid = pacienteId, Estado = EstadoDerechohabiencia.Vigente });
        _expediente.BuscarPacientePorUuidAsync(pacienteId, Arg.Any<CancellationToken>())
            .Returns(new ExpedientePacienteDto(
                pacienteId, "Luis Pérez", null, 45, "M", false, null, null, [], []));

        _sender.Send(Arg.Any<NotificarTrabajoSocialCommand>(), Arg.Any<CancellationToken>())
            .Returns(Resultado<NotificarTrabajoSocialResponse>.Ok(
                new NotificarTrabajoSocialResponse(Guid.NewGuid(), "TS-SIM-SINRESP", TipoNotificacionTrabajoSocial.PacienteSinResponsable, false, DateTimeOffset.UtcNow)));

        var handler = new RegistrarIngresoUrgenciasHandler(_ingresoRepo, _validacionRepo, _expediente, _usuario, _sender);

        var cmd = new RegistrarIngresoUrgenciasCommand(
            pacienteId,
            "Traumatismo leve",
            FormaLlegada.Ambulancia,
            TipoDerechohabiente.Pensionado);

        var resultado = await handler.Handle(cmd, CancellationToken.None);

        Assert.True(resultado.Exito);
        Assert.Equal("TS-SIM-SINRESP", resultado.Valor!.FolioNotificacionSinResponsable);

        await _sender.Received(1).Send(
            Arg.Is<NotificarTrabajoSocialCommand>(c =>
                c.Tipo == TipoNotificacionTrabajoSocial.PacienteSinResponsable &&
                c.PacienteUuid == pacienteId),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_IngresoActivoDuplicado_RechazaConError()
    {
        var pacienteId = Guid.NewGuid();
        _ingresoRepo.ExisteIngresoActivoPorPacienteAsync(pacienteId, Arg.Any<CancellationToken>()).Returns(true);

        var handler = new RegistrarIngresoUrgenciasHandler(_ingresoRepo, _validacionRepo, _expediente, _usuario, _sender);

        var resultado = await handler.Handle(
            new RegistrarIngresoUrgenciasCommand(pacienteId, "Fiebre", FormaLlegada.PropioPie, TipoDerechohabiente.Familiar),
            CancellationToken.None);

        Assert.False(resultado.Exito);
        Assert.Equal("INGRESO_ACTIVO_DUPLICADO", resultado.CodigoError);
        await _ingresoRepo.DidNotReceive().GuardarAsync(Arg.Any<IngresoUrgencias>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_SinValidacionVigenteEnCU02_RechazaIngreso()
    {
        var pacienteId = Guid.NewGuid();
        _ingresoRepo.ExisteIngresoActivoPorPacienteAsync(pacienteId, Arg.Any<CancellationToken>()).Returns(false);
        _validacionRepo.ObtenerUltimaPorPacienteAsync(pacienteId, Arg.Any<CancellationToken>())
            .Returns(new ValidacionDerechohabiencia { PacienteUuid = pacienteId, Estado = EstadoDerechohabiencia.Vencido });

        var handler = new RegistrarIngresoUrgenciasHandler(_ingresoRepo, _validacionRepo, _expediente, _usuario, _sender);

        var resultado = await handler.Handle(
            new RegistrarIngresoUrgenciasCommand(pacienteId, "Dolor", FormaLlegada.PropioPie, TipoDerechohabiente.Trabajador),
            CancellationToken.None);

        Assert.False(resultado.Exito);
        Assert.Equal("DERECHOHABIENCIA_NO_VIGENTE", resultado.CodigoError);
    }

    [Fact]
    public async Task Handle_PacienteInexistenteEnExpediente_RechazaIngreso()
    {
        var pacienteId = Guid.NewGuid();
        _ingresoRepo.ExisteIngresoActivoPorPacienteAsync(pacienteId, Arg.Any<CancellationToken>()).Returns(false);
        _validacionRepo.ObtenerUltimaPorPacienteAsync(pacienteId, Arg.Any<CancellationToken>())
            .Returns(new ValidacionDerechohabiencia { PacienteUuid = pacienteId, Estado = EstadoDerechohabiencia.Vigente });
        _expediente.BuscarPacientePorUuidAsync(pacienteId, Arg.Any<CancellationToken>())
            .Returns((ExpedientePacienteDto?)null);

        var handler = new RegistrarIngresoUrgenciasHandler(_ingresoRepo, _validacionRepo, _expediente, _usuario, _sender);

        var resultado = await handler.Handle(
            new RegistrarIngresoUrgenciasCommand(pacienteId, "Dolor", FormaLlegada.PropioPie, TipoDerechohabiente.Trabajador),
            CancellationToken.None);

        Assert.False(resultado.Exito);
        Assert.Equal("PACIENTE_NO_ENCONTRADO_EN_EXPEDIENTE", resultado.CodigoError);
    }

    [Fact]
    public void Validator_TipoNoIdentificadoYOperadorNoSql_FallaValidacion()
    {
        var validator = new RegistrarIngresoUrgenciasValidator();

        var cmd = new RegistrarIngresoUrgenciasCommand(
            Guid.NewGuid(),
            "Dolor $where 1==1",
            FormaLlegada.PropioPie,
            TipoDerechohabiente.NoIdentificado);

        var resultado = validator.Validate(cmd);

        Assert.False(resultado.IsValid);
        Assert.Contains(resultado.Errors, e => e.PropertyName == nameof(cmd.MotivoConsulta));
        Assert.Contains(resultado.Errors, e => e.PropertyName == nameof(cmd.TipoDerechohabiente));
    }
}
