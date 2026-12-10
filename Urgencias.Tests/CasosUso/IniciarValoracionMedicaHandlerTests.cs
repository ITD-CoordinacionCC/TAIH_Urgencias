using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Urgencias.Application.CasosUso.Valoracion.IniciarValoracionMedica;
using Urgencias.Application.Comun.Seguridad;
using Urgencias.Application.ModulosExternos;
using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Application.Repositorios;
using Urgencias.Domain.Constantes;
using Urgencias.Domain.Entidades;
using Urgencias.Domain.Enums;
using Xunit;

namespace Urgencias.Tests.CasosUso;

public sealed class IniciarValoracionMedicaHandlerTests
{
    private readonly IIngresoUrgenciasRepositorio _ingresos = Substitute.For<IIngresoUrgenciasRepositorio>();
    private readonly IRegistroClinicoRepositorio _registroClinico = Substitute.For<IRegistroClinicoRepositorio>();
    private readonly IExpedienteClinicoCliente _expediente = Substitute.For<IExpedienteClinicoCliente>();
    private readonly IUsuarioActual _usuario = Substitute.For<IUsuarioActual>();
    private readonly Guid _medicoUuid = Guid.NewGuid();

    public IniciarValoracionMedicaHandlerTests()
    {
        _usuario.UsuarioId.Returns("med-01");
        _usuario.Nombre.Returns("Dra. Ana Ruiz");
        _usuario.PersonalUuid.Returns((Guid?)_medicoUuid);
        _usuario.Rol.Returns(RolesUrgencias.Medico);
    }

    private IniciarValoracionMedicaHandler CrearHandler() =>
        new(_ingresos, _registroClinico, _expediente, _usuario, NullLogger<IniciarValoracionMedicaHandler>.Instance);

    private IngresoUrgencias CrearIngreso(EstadoIngresoUrgencias estado)
    {
        var ingreso = new IngresoUrgencias
        {
            Folio = "URG-20261210-00000001",
            PacienteUuid = Guid.NewGuid(),
            Estado = estado
        };

        _ingresos.ObtenerPorFolioAsync(ingreso.Folio, Arg.Any<CancellationToken>()).Returns(ingreso);
        return ingreso;
    }

    private static ExpedientePacienteDto CrearExpediente(Guid pacienteUuid) =>
        new(
            pacienteUuid,
            "Paciente de prueba",
            FechaNacimiento: null,
            EdadAnios: 28,
            Sexo: "F",
            EstaEmbarazada: false,
            GrupoSanguineo: GrupoSanguineo.O,
            FactorRh: FactorRh.Negativo,
            Alergias: ["Penicilina"],
            AntecedentesCronicos: ["Asma"]);

    [Fact]
    public async Task Handle_IngresoEnEsperaDeAtencion_IniciaValoracionConAntecedentes()
    {
        var ingreso = CrearIngreso(EstadoIngresoUrgencias.EnEsperaDeAtencion);
        _expediente.BuscarPacientePorUuidAsync(ingreso.PacienteUuid, Arg.Any<CancellationToken>())
            .Returns(CrearExpediente(ingreso.PacienteUuid));
        _registroClinico.IniciarValoracionAsync(
                ingreso.Id, Arg.Any<ValoracionMedica>(), Arg.Any<GrupoSanguineo?>(), Arg.Any<FactorRh?>(), Arg.Any<CancellationToken>())
            .Returns(true);

        var resultado = await CrearHandler().Handle(new IniciarValoracionMedicaCommand(ingreso.Folio), CancellationToken.None);

        Assert.True(resultado.Exito);
        Assert.Equal(EstadoIngresoUrgencias.EnAtencion, resultado.Valor!.Estado);
        Assert.True(resultado.Valor.AntecedentesConsultados);
        Assert.Contains("Penicilina", resultado.Valor.Alergias);
        Assert.Equal(GrupoSanguineo.O, resultado.Valor.GrupoSanguineo);

        await _registroClinico.Received(1).IniciarValoracionAsync(
            ingreso.Id,
            Arg.Is<ValoracionMedica>(v =>
                v.MedicoUsuarioId == "med-01" &&
                v.MedicoPersonalUuid == _medicoUuid &&
                v.AntecedentesConsultados),
            GrupoSanguineo.O,
            FactorRh.Negativo,
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_ExpedienteNoResponde_IniciaValoracionSinAntecedentes()
    {
        var ingreso = CrearIngreso(EstadoIngresoUrgencias.EnEsperaDeAtencion);
        _expediente.BuscarPacientePorUuidAsync(ingreso.PacienteUuid, Arg.Any<CancellationToken>())
            .ThrowsAsync(new TimeoutException("Expediente no respondió en 5 s."));
        _registroClinico.IniciarValoracionAsync(
                ingreso.Id, Arg.Any<ValoracionMedica>(), Arg.Any<GrupoSanguineo?>(), Arg.Any<FactorRh?>(), Arg.Any<CancellationToken>())
            .Returns(true);

        var resultado = await CrearHandler().Handle(new IniciarValoracionMedicaCommand(ingreso.Folio), CancellationToken.None);

        Assert.True(resultado.Exito);
        Assert.False(resultado.Valor!.AntecedentesConsultados);
        Assert.Empty(resultado.Valor.Alergias);

        await _registroClinico.Received(1).IniciarValoracionAsync(
            ingreso.Id,
            Arg.Is<ValoracionMedica>(v => !v.AntecedentesConsultados),
            (GrupoSanguineo?)null,
            (FactorRh?)null,
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_FolioInexistente_DevuelveFolioNoEncontrado()
    {
        _ingresos.ObtenerPorFolioAsync("URG-NO-EXISTE", Arg.Any<CancellationToken>()).Returns((IngresoUrgencias?)null);

        var resultado = await CrearHandler().Handle(new IniciarValoracionMedicaCommand("URG-NO-EXISTE"), CancellationToken.None);

        Assert.False(resultado.Exito);
        Assert.Equal("FOLIO_NO_ENCONTRADO", resultado.CodigoError);
        await _expediente.DidNotReceiveWithAnyArgs().BuscarPacientePorUuidAsync(Guid.Empty, default);
    }

    [Fact]
    public async Task Handle_SinTriage_DevuelveTriagePendiente()
    {
        var ingreso = CrearIngreso(EstadoIngresoUrgencias.EnEsperaDeTriage);

        var resultado = await CrearHandler().Handle(new IniciarValoracionMedicaCommand(ingreso.Folio), CancellationToken.None);

        Assert.False(resultado.Exito);
        Assert.Equal("TRIAGE_PENDIENTE", resultado.CodigoError);
    }

    [Fact]
    public async Task Handle_ValoracionYaIniciada_DevuelveConflicto()
    {
        var ingreso = CrearIngreso(EstadoIngresoUrgencias.EnAtencion);

        var resultado = await CrearHandler().Handle(new IniciarValoracionMedicaCommand(ingreso.Folio), CancellationToken.None);

        Assert.False(resultado.Exito);
        Assert.Equal("VALORACION_YA_INICIADA", resultado.CodigoError);
        await _registroClinico.DidNotReceiveWithAnyArgs().IniciarValoracionAsync(Guid.Empty, default!, default, default, default);
    }

    [Fact]
    public async Task Handle_OtroMedicoLaInicioAlMismoTiempo_DevuelveConflicto()
    {
        var ingreso = CrearIngreso(EstadoIngresoUrgencias.EnEsperaDeAtencion);
        _expediente.BuscarPacientePorUuidAsync(ingreso.PacienteUuid, Arg.Any<CancellationToken>())
            .Returns(CrearExpediente(ingreso.PacienteUuid));
        _registroClinico.IniciarValoracionAsync(
                ingreso.Id, Arg.Any<ValoracionMedica>(), Arg.Any<GrupoSanguineo?>(), Arg.Any<FactorRh?>(), Arg.Any<CancellationToken>())
            .Returns(false);

        var resultado = await CrearHandler().Handle(new IniciarValoracionMedicaCommand(ingreso.Folio), CancellationToken.None);

        Assert.False(resultado.Exito);
        Assert.Equal("VALORACION_YA_INICIADA", resultado.CodigoError);
    }
}