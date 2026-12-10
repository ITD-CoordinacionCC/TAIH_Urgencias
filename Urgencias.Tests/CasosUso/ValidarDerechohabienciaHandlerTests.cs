using MediatR;
using NSubstitute;
using Urgencias.Application.CasosUso.Recepcion.NotificarTrabajoSocial;
using Urgencias.Application.CasosUso.Recepcion.ValidarDerechohabiencia;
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

public sealed class ValidarDerechohabienciaHandlerTests
{
    private readonly ITrabajoSocialCliente _trabajoSocial = Substitute.For<ITrabajoSocialCliente>();
    private readonly IValidacionDerechohabienciaRepositorio _repositorio = Substitute.For<IValidacionDerechohabienciaRepositorio>();
    private readonly IUsuarioActual _usuarioActual = Substitute.For<IUsuarioActual>();
    private readonly ISender _sender = Substitute.For<ISender>();

    public ValidarDerechohabienciaHandlerTests()
    {
        _usuarioActual.EstaAutenticado.Returns(true);
        _usuarioActual.UsuarioId.Returns("rec-01");
        _usuarioActual.Rol.Returns(RolesUrgencias.Recepcionista);
    }

    [Fact]
    public async Task Handle_DerechohabienciaVigente_GuardaResultadoYNoNotificaRechazo()
    {
        var pacienteId = Guid.NewGuid();
        _trabajoSocial.ValidarDerechohabienciaAsync(pacienteId, Arg.Any<CancellationToken>())
            .Returns(new ResultadoDerechohabienciaExterno(pacienteId, EstadoDerechohabiencia.Vigente, "Trabajador", null));

        var handler = new ValidarDerechohabienciaHandler(_trabajoSocial, _repositorio, _usuarioActual, _sender);

        var resultado = await handler.Handle(new ValidarDerechohabienciaCommand(pacienteId), CancellationToken.None);

        Assert.True(resultado.Exito);
        Assert.NotNull(resultado.Valor);
        Assert.True(resultado.Valor.IngresoPermitido);
        Assert.Equal(EstadoDerechohabiencia.Vigente, resultado.Valor.Estado);
        Assert.Null(resultado.Valor.FolioNotificacionTrabajoSocial);

        await _repositorio.Received(1).GuardarAsync(
            Arg.Is<ValidacionDerechohabiencia>(v => v.PacienteUuid == pacienteId && v.IngresoPermitido),
            Arg.Any<CancellationToken>());

        await _sender.DidNotReceive().Send(Arg.Any<NotificarTrabajoSocialCommand>(), Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(EstadoDerechohabiencia.Vencido)]
    [InlineData(EstadoDerechohabiencia.NoRegistrado)]
    public async Task Handle_DerechohabienciaNoVigente_RechazaGuardaYLanzaCU06(EstadoDerechohabiencia estadoRechazado)
    {
        var pacienteId = Guid.NewGuid();
        _trabajoSocial.ValidarDerechohabienciaAsync(pacienteId, Arg.Any<CancellationToken>())
            .Returns(new ResultadoDerechohabienciaExterno(pacienteId, estadoRechazado, null, "Sin cobertura activa"));

        _sender.Send(Arg.Any<NotificarTrabajoSocialCommand>(), Arg.Any<CancellationToken>())
            .Returns(Resultado<NotificarTrabajoSocialResponse>.Ok(
                new NotificarTrabajoSocialResponse(
                    Guid.NewGuid(),
                    "TS-SIM-ABC123",
                    TipoNotificacionTrabajoSocial.RechazoDerechohabiencia,
                    false,
                    DateTimeOffset.UtcNow)));

        var handler = new ValidarDerechohabienciaHandler(_trabajoSocial, _repositorio, _usuarioActual, _sender);

        var resultado = await handler.Handle(
            new ValidarDerechohabienciaCommand(pacienteId, "Documentación incompleta"),
            CancellationToken.None);

        Assert.False(resultado.Exito);
        Assert.Equal("DERECHOHABIENCIA_RECHAZADA", resultado.CodigoError);
        Assert.NotNull(resultado.Valor);
        Assert.False(resultado.Valor.IngresoPermitido);
        Assert.Equal("TS-SIM-ABC123", resultado.Valor.FolioNotificacionTrabajoSocial);
        Assert.Contains("Documentación incompleta", resultado.Valor.MotivoRechazo);

        await _sender.Received(1).Send(
            Arg.Is<NotificarTrabajoSocialCommand>(cmd =>
                cmd.Tipo == TipoNotificacionTrabajoSocial.RechazoDerechohabiencia &&
                cmd.PacienteUuid == pacienteId &&
                cmd.Motivo.Contains("Documentación incompleta")),
            Arg.Any<CancellationToken>());

        await _repositorio.Received(1).GuardarAsync(
            Arg.Is<ValidacionDerechohabiencia>(v =>
                v.PacienteUuid == pacienteId &&
                !v.IngresoPermitido &&
                v.FolioNotificacionTrabajoSocial == "TS-SIM-ABC123"),
            Arg.Any<CancellationToken>());
    }
}
