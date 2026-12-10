using NSubstitute;
using Urgencias.Application.CasosUso.Recepcion.NotificarTrabajoSocial;
using Urgencias.Application.Comun.Seguridad;
using Urgencias.Application.ModulosExternos;
using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Application.Repositorios;
using Urgencias.Domain.Constantes;
using Urgencias.Domain.Entidades;
using Urgencias.Domain.Enums;
using Xunit;

namespace Urgencias.Tests.CasosUso;

public sealed class NotificarTrabajoSocialHandlerTests
{
    [Fact]
    public async Task Handle_EnviaATrabajoSocialYGuardaEnSolicitudesExternasYRegistroLocal()
    {
        var cliente = Substitute.For<ITrabajoSocialCliente>();
        var repositorio = Substitute.For<INotificacionTrabajoSocialRepositorio>();
        var solExternasRepo = Substitute.For<ISolicitudExternaRepositorio>();
        solExternasRepo.ObtenerOCrearAntesDeEnviarAsync(Arg.Any<SolicitudExternaRegistro>(), Arg.Any<CancellationToken>())
            .Returns(call => call.Arg<SolicitudExternaRegistro>());

        var usuario = Substitute.For<IUsuarioActual>();
        usuario.UsuarioId.Returns("med-01");
        usuario.Rol.Returns(RolesUrgencias.Medico);

        cliente.EnviarNotificacionAsync(Arg.Any<SolicitudNotificacionTrabajoSocial>(), Arg.Any<CancellationToken>())
            .Returns(new AcuseNotificacionTrabajoSocial("TS-SIM-999999", DateTimeOffset.UtcNow));

        var handler = new NotificarTrabajoSocialHandler(cliente, repositorio, solExternasRepo, usuario);

        var cmd = new NotificarTrabajoSocialCommand(
            TipoNotificacionTrabajoSocial.CasoMedicoLegal,
            Guid.NewGuid(),
            "URG-0010",
            "Lesión por arma blanca, requiere aviso al MP",
            RequiereAvisoMinisterioPublico: true);

        var resultado = await handler.Handle(cmd, CancellationToken.None);

        Assert.True(resultado.Exito);
        Assert.Equal("TS-SIM-999999", resultado.Valor!.FolioNotificacion);
        Assert.True(resultado.Valor.RequiereAvisoMinisterioPublico);

        await solExternasRepo.Received(1).ObtenerOCrearAntesDeEnviarAsync(
            Arg.Is<SolicitudExternaRegistro>(s => s.Modulo == DepartamentoExterno.TrabajoSocial && s.ModuloOrigen == "URG"),
            Arg.Any<CancellationToken>());

        await solExternasRepo.Received(1).RegistrarResultadoEnvioAsync(
            Arg.Any<Guid>(),
            "TS-SIM-999999",
            EstadoSolicitudExternaRegistro.Enviada,
            "ENVIADA",
            Arg.Is<string?>(e => e == null),
            Arg.Any<DateTimeOffset>(),
            Arg.Any<CancellationToken>());

        await repositorio.Received(1).GuardarAsync(
            Arg.Is<NotificacionTrabajoSocial>(n =>
                n.FolioNotificacion == "TS-SIM-999999" &&
                n.Tipo == TipoNotificacionTrabajoSocial.CasoMedicoLegal &&
                n.RequiereAvisoMinisterioPublico),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public void Validator_CasoMedicoLegalSinAvisoMinisterioPublico_FallaValidacion()
    {
        var validator = new NotificarTrabajoSocialValidator();

        var cmd = new NotificarTrabajoSocialCommand(
            TipoNotificacionTrabajoSocial.CasoMedicoLegal,
            Guid.NewGuid(),
            "URG-0010",
            "Caso médico-legal",
            RequiereAvisoMinisterioPublico: false);

        var resultado = validator.Validate(cmd);

        Assert.False(resultado.IsValid);
        Assert.Contains(resultado.Errors, e => e.PropertyName == nameof(NotificarTrabajoSocialCommand.RequiereAvisoMinisterioPublico));
    }
}
