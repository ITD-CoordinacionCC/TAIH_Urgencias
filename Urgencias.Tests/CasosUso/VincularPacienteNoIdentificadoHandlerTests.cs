using MediatR;
using NSubstitute;
using Urgencias.Application.CasosUso.Recepcion.ValidarDerechohabiencia;
using Urgencias.Application.CasosUso.Recepcion.VincularPacienteNoIdentificado;
using Urgencias.Application.Comun;
using Urgencias.Application.ModulosExternos;
using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Application.Repositorios;
using Urgencias.Domain.Entidades;
using Urgencias.Domain.Enums;
using Xunit;

namespace Urgencias.Tests.CasosUso;

public sealed class VincularPacienteNoIdentificadoHandlerTests
{
    private readonly IIngresoUrgenciasRepositorio _ingresoRepo = Substitute.For<IIngresoUrgenciasRepositorio>();
    private readonly IExpedienteClinicoCliente _expediente = Substitute.For<IExpedienteClinicoCliente>();
    private readonly ISender _sender = Substitute.For<ISender>();

    [Fact]
    public async Task Handle_VinculaConUuidRealYLanzaCU02Vigente_ActualizaIngreso()
    {
        var uuidProvisional = Guid.NewGuid();
        var uuidReal = Guid.NewGuid();
        var validacionId = Guid.NewGuid();

        var ingresoExistente = new IngresoUrgencias
        {
            Folio = "PROV-20261210-ABCD1234",
            PacienteUuid = uuidProvisional,
            PacienteUuidProvisional = uuidProvisional,
            EsNoIdentificado = true,
            NombrePaciente = "No identificado",
            Estado = EstadoIngresoUrgencias.EnEsperaDeAtencion
        };

        _ingresoRepo.ObtenerPorFolioAsync(ingresoExistente.Folio, Arg.Any<CancellationToken>())
            .Returns(ingresoExistente);
        _ingresoRepo.ExisteIngresoActivoPorPacienteAsync(uuidReal, Arg.Any<CancellationToken>())
            .Returns(false);

        _expediente.BuscarPacientePorUuidAsync(uuidReal, Arg.Any<CancellationToken>())
            .Returns(new ExpedientePacienteDto(
                uuidReal, "Jorge Morales", new DateOnly(1985, 3, 12), 41, "M", false,
                GrupoSanguineo.A, FactorRh.Positivo, [], ["Hipertensión"]));
        _expediente.VincularPacienteProvisionalAsync(uuidProvisional, uuidReal, Arg.Any<CancellationToken>())
            .Returns(true);

        _sender.Send(Arg.Any<ValidarDerechohabienciaCommand>(), Arg.Any<CancellationToken>())
            .Returns(Resultado<ValidarDerechohabienciaResponse>.Ok(
                new ValidarDerechohabienciaResponse(
                    validacionId, uuidReal, EstadoDerechohabiencia.Vigente, true,
                    "Trabajador", null, null, DateTimeOffset.UtcNow)));

        var handler = new VincularPacienteNoIdentificadoHandler(_ingresoRepo, _expediente, _sender);

        var cmd = new VincularPacienteNoIdentificadoCommand(
            ingresoExistente.Folio,
            uuidReal,
            TipoDerechohabiente.Trabajador,
            ResponsableNombre: "María Morales");

        var resultado = await handler.Handle(cmd, CancellationToken.None);

        Assert.True(resultado.Exito);
        Assert.NotNull(resultado.Valor);
        Assert.Equal(uuidProvisional, resultado.Valor.PacienteUuidProvisional);
        Assert.Equal(uuidReal, resultado.Valor.PacienteUuidReal);
        Assert.Equal("Jorge Morales", resultado.Valor.NombrePaciente);
        Assert.Equal(41, resultado.Valor.EdadPacienteAnios);
        Assert.True(resultado.Valor.DerechohabienciaVigente);
        Assert.Equal(EstadoDerechohabiencia.Vigente, resultado.Valor.EstadoDerechohabiencia);

        await _expediente.Received(1).VincularPacienteProvisionalAsync(uuidProvisional, uuidReal, Arg.Any<CancellationToken>());
        await _sender.Received(1).Send(
            Arg.Is<ValidarDerechohabienciaCommand>(c => c.PacienteUuid == uuidReal),
            Arg.Any<CancellationToken>());
        await _ingresoRepo.Received(1).ActualizarAsync(
            Arg.Is<IngresoUrgencias>(i =>
                !i.EsNoIdentificado &&
                i.PacienteUuid == uuidReal &&
                i.PacienteUuidProvisional == uuidProvisional &&
                i.ValidacionDerechohabienciaId == validacionId),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_SiCU02ResultaVencido_ConservaIdentidadYReportaFolioRechazo()
    {
        var uuidProvisional = Guid.NewGuid();
        var uuidReal = Guid.NewGuid();

        var ingresoExistente = new IngresoUrgencias
        {
            Folio = "PROV-20261210-ZZZZ9999",
            PacienteUuid = uuidProvisional,
            EsNoIdentificado = true,
            Estado = EstadoIngresoUrgencias.EnAtencion
        };

        _ingresoRepo.ObtenerPorFolioAsync(ingresoExistente.Folio, Arg.Any<CancellationToken>()).Returns(ingresoExistente);
        _ingresoRepo.ExisteIngresoActivoPorPacienteAsync(uuidReal, Arg.Any<CancellationToken>()).Returns(false);
        _expediente.BuscarPacientePorUuidAsync(uuidReal, Arg.Any<CancellationToken>())
            .Returns(new ExpedientePacienteDto(uuidReal, "Pedro Ruiz", null, 50, "M", false, null, null, [], []));

        _sender.Send(Arg.Any<ValidarDerechohabienciaCommand>(), Arg.Any<CancellationToken>())
            .Returns(Resultado<ValidarDerechohabienciaResponse>.Fallo(
                "DERECHOHABIENCIA_RECHAZADA",
                "Vigencia vencida",
                new ValidarDerechohabienciaResponse(
                    Guid.NewGuid(), uuidReal, EstadoDerechohabiencia.Vencido, false,
                    "Trabajador", "Vigencia vencida", "TS-SIM-RECHAZO", DateTimeOffset.UtcNow)));

        var handler = new VincularPacienteNoIdentificadoHandler(_ingresoRepo, _expediente, _sender);

        var resultado = await handler.Handle(
            new VincularPacienteNoIdentificadoCommand(ingresoExistente.Folio, uuidReal, TipoDerechohabiente.Trabajador),
            CancellationToken.None);

        Assert.True(resultado.Exito);
        Assert.False(resultado.Valor!.DerechohabienciaVigente);
        Assert.Equal(EstadoDerechohabiencia.Vencido, resultado.Valor.EstadoDerechohabiencia);
        Assert.Equal("TS-SIM-RECHAZO", resultado.Valor.FolioNotificacionRechazo);
    }

    [Fact]
    public async Task Handle_FolioYaVinculado_RechazaConError()
    {
        var ingresoYaIdentificado = new IngresoUrgencias
        {
            Folio = "URG-20261210-12345678",
            PacienteUuid = Guid.NewGuid(),
            EsNoIdentificado = false,
            Estado = EstadoIngresoUrgencias.EnEsperaDeTriage
        };

        _ingresoRepo.ObtenerPorFolioAsync(ingresoYaIdentificado.Folio, Arg.Any<CancellationToken>())
            .Returns(ingresoYaIdentificado);

        var handler = new VincularPacienteNoIdentificadoHandler(_ingresoRepo, _expediente, _sender);

        var resultado = await handler.Handle(
            new VincularPacienteNoIdentificadoCommand(ingresoYaIdentificado.Folio, Guid.NewGuid(), TipoDerechohabiente.Familiar),
            CancellationToken.None);

        Assert.False(resultado.Exito);
        Assert.Equal("INGRESO_YA_VINCULADO", resultado.CodigoError);
    }
}
