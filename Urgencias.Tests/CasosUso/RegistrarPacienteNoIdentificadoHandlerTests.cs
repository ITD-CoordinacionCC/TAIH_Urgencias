using MediatR;
using NSubstitute;
using Urgencias.Application.CasosUso.Recepcion.NotificarTrabajoSocial;
using Urgencias.Application.CasosUso.Recepcion.RegistrarPacienteNoIdentificado;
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

public sealed class RegistrarPacienteNoIdentificadoHandlerTests
{
    [Fact]
    public async Task Handle_CreaFolioYUuidProvisional_GuardaYNotificaATrabajoSocial()
    {
        var ingresoRepo = Substitute.For<IIngresoUrgenciasRepositorio>();
        var expediente = Substitute.For<IExpedienteClinicoCliente>();
        var usuario = Substitute.For<IUsuarioActual>();
        var sender = Substitute.For<ISender>();

        usuario.UsuarioId.Returns("rec-01");
        usuario.Rol.Returns(RolesUrgencias.Recepcionista);

        var uuidProvisional = Guid.NewGuid();
        expediente.RegistrarPacienteProvisionalAsync(Arg.Any<SolicitudPacienteProvisional>(), Arg.Any<CancellationToken>())
            .Returns(uuidProvisional);

        sender.Send(Arg.Any<NotificarTrabajoSocialCommand>(), Arg.Any<CancellationToken>())
            .Returns(Resultado<NotificarTrabajoSocialResponse>.Ok(
                new NotificarTrabajoSocialResponse(
                    Guid.NewGuid(),
                    "TS-SIM-NOID",
                    TipoNotificacionTrabajoSocial.PacienteNoIdentificado,
                    false,
                    DateTimeOffset.UtcNow)));

        var handler = new RegistrarPacienteNoIdentificadoHandler(ingresoRepo, expediente, usuario, sender);

        var cmd = new RegistrarPacienteNoIdentificadoCommand(
            "Politraumatismo por accidente vial",
            "Masculino aprox. 35 años, chamarra azul, tatuaje en antebrazo",
            FormaLlegada.Ambulancia,
            SexoAparente: "M",
            EdadEstimadaAnios: 35);

        var resultado = await handler.Handle(cmd, CancellationToken.None);

        Assert.True(resultado.Exito);
        Assert.NotNull(resultado.Valor);
        Assert.StartsWith("URG-PROV-", resultado.Valor.FolioProvisional);
        Assert.Equal(uuidProvisional, resultado.Valor.PacienteUuidProvisional);
        Assert.Equal("TS-SIM-NOID", resultado.Valor.FolioNotificacionTrabajoSocial);

        await ingresoRepo.Received(1).GuardarAsync(
            Arg.Is<IngresoUrgencias>(i =>
                i.EsNoIdentificado &&
                i.PacienteUuid == uuidProvisional &&
                i.PacienteUuidProvisional == uuidProvisional &&
                i.TipoDerechohabiente == TipoDerechohabiente.NoIdentificado &&
                i.FolioNotificacionTrabajoSocial == "TS-SIM-NOID"),
            Arg.Any<CancellationToken>());

        await sender.Received(1).Send(
            Arg.Is<NotificarTrabajoSocialCommand>(c =>
                c.Tipo == TipoNotificacionTrabajoSocial.PacienteNoIdentificado &&
                c.PacienteUuid == uuidProvisional),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public void Validator_EdadImposibleYOperadorNoSql_FallaValidacion()
    {
        var validator = new RegistrarPacienteNoIdentificadoValidator();

        var cmd = new RegistrarPacienteNoIdentificadoCommand(
            "Accidente",
            "Descripción { $ne: 1 }",
            FormaLlegada.Ambulancia,
            EdadEstimadaAnios: 250);

        var resultado = validator.Validate(cmd);

        Assert.False(resultado.IsValid);
        Assert.Contains(resultado.Errors, e => e.PropertyName == nameof(cmd.DescripcionFisica));
        Assert.Contains(resultado.Errors, e => e.PropertyName == nameof(cmd.EdadEstimadaAnios));
    }
}
