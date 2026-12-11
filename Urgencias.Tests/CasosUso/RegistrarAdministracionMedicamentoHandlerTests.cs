using NSubstitute;
using Urgencias.Application.CasosUso.Medicamentos.RegistrarAdministracionMedicamento;
using Urgencias.Application.Comun.Seguridad;
using Urgencias.Application.Repositorios;
using Urgencias.Domain.Constantes;
using Urgencias.Domain.Entidades;
using Urgencias.Domain.Enums;
using Xunit;

namespace Urgencias.Tests.CasosUso;

/// <summary>Pruebas de CU20: registrar administración de medicamento.</summary>
public sealed class RegistrarAdministracionMedicamentoHandlerTests
{
    private readonly IIngresoUrgenciasRepositorio _ingresos = Substitute.For<IIngresoUrgenciasRepositorio>();
    private readonly IRegistroClinicoRepositorio _registroClinico = Substitute.For<IRegistroClinicoRepositorio>();
    private readonly IUsuarioActual _usuario = Substitute.For<IUsuarioActual>();

    public RegistrarAdministracionMedicamentoHandlerTests()
    {
        _usuario.UsuarioId.Returns("enf-01");
        _usuario.Rol.Returns(RolesUrgencias.Enfermeria);
    }

    private RegistrarAdministracionMedicamentoHandler CrearHandler() => new(_ingresos, _registroClinico, _usuario);

    private IngresoUrgencias CrearIngreso(EstadoIngresoUrgencias estado = EstadoIngresoUrgencias.EnEsperaDeAtencion)
    {
        var ingreso = new IngresoUrgencias
        {
            Folio = "URG-20261210-80000001",
            PacienteUuid = Guid.NewGuid(),
            HoraLlegadaUtc = DateTimeOffset.UtcNow.AddMinutes(-40),
            Estado = estado
        };

        _ingresos.ObtenerPorFolioAsync(ingreso.Folio, Arg.Any<CancellationToken>()).Returns(ingreso);
        _registroClinico.AgregarAdministracionMedicamentoAsync(
                ingreso.Id, Arg.Any<RegistroAdministracionMedicamento>(), Arg.Any<CancellationToken>())
            .Returns(true);
        return ingreso;
    }

    private static RegistrarAdministracionMedicamentoCommand Comando(string folio, DateTimeOffset? hora = null) =>
        new(folio,
            "Paracetamol solución inyectable",
            1,
            UnidadDosis.G,
            ViaAdministracion.Intravenosa,
            hora ?? DateTimeOffset.UtcNow.AddMinutes(-5),
            "010.000.5721.00",
            "Fiebre de 39.2 °C");

    [Fact]
    public async Task Handle_IngresoActivo_RegistraLaAdministracion()
    {
        // No exige valoración iniciada: el paciente puede estar todavía en espera de atención.
        var ingreso = CrearIngreso(EstadoIngresoUrgencias.EnEsperaDeAtencion);

        var resultado = await CrearHandler().Handle(Comando(ingreso.Folio), CancellationToken.None);

        Assert.True(resultado.Exito);
        Assert.Equal("Paracetamol solución inyectable", resultado.Valor!.Medicamento);
        await _registroClinico.Received(1).AgregarAdministracionMedicamentoAsync(
            ingreso.Id,
            Arg.Is<RegistroAdministracionMedicamento>(a =>
                a.Dosis == 1 &&
                a.Unidad == UnidadDosis.G &&
                a.Via == ViaAdministracion.Intravenosa &&
                a.ClaveCuadroBasico == "010.000.5721.00" &&
                a.RegistradoPor == "enf-01" &&
                a.RolRegistro == RolesUrgencias.Enfermeria),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_FolioInexistente_DevuelveFolioNoEncontrado()
    {
        _ingresos.ObtenerPorFolioAsync("URG-NO-EXISTE", Arg.Any<CancellationToken>()).Returns((IngresoUrgencias?)null);

        var resultado = await CrearHandler().Handle(Comando("URG-NO-EXISTE"), CancellationToken.None);

        Assert.False(resultado.Exito);
        Assert.Equal("FOLIO_NO_ENCONTRADO", resultado.CodigoError);
    }

    [Fact]
    public async Task Handle_IngresoEgresado_DevuelveIngresoNoActivo()
    {
        var ingreso = CrearIngreso(EstadoIngresoUrgencias.Egresado);

        var resultado = await CrearHandler().Handle(Comando(ingreso.Folio), CancellationToken.None);

        Assert.False(resultado.Exito);
        Assert.Equal("INGRESO_NO_ACTIVO", resultado.CodigoError);
        await _registroClinico.DidNotReceiveWithAnyArgs().AgregarAdministracionMedicamentoAsync(Guid.Empty, default!, default);
    }

    [Fact]
    public async Task Handle_HoraAntesDeLaLlegada_DevuelveHoraAntesDelIngreso()
    {
        var ingreso = CrearIngreso();

        var resultado = await CrearHandler().Handle(
            Comando(ingreso.Folio, DateTimeOffset.UtcNow.AddHours(-3)), CancellationToken.None);

        Assert.False(resultado.Exito);
        Assert.Equal("HORA_ANTES_DEL_INGRESO", resultado.CodigoError);
    }

    [Fact]
    public void Validator_ReglasDeDosisHoraYTexto()
    {
        var validator = new RegistrarAdministracionMedicamentoValidator();
        var ahora = DateTimeOffset.UtcNow;

        Assert.True(validator.Validate(Comando("URG-20261210-1")).IsValid);

        Assert.False(validator.Validate(Comando("URG-20261210-1") with { Dosis = 0 }).IsValid);
        Assert.False(validator.Validate(Comando("URG-20261210-1", ahora.AddHours(1))).IsValid);
        Assert.False(validator.Validate(Comando("URG-20261210-1") with { Medicamento = "" }).IsValid);
        Assert.False(validator.Validate(Comando("{\"$ne\":1}")).IsValid);
        Assert.True(validator.Validate(Comando("URG-20261210-1") with { ClaveCuadroBasico = null, Observaciones = null }).IsValid);
    }
}
