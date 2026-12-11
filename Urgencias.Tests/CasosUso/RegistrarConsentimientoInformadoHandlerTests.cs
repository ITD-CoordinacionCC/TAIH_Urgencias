using NSubstitute;
using Urgencias.Application.CasosUso.Procedimientos.RegistrarConsentimientoInformado;
using Urgencias.Application.Comun.Seguridad;
using Urgencias.Application.Repositorios;
using Urgencias.Domain.Constantes;
using Urgencias.Domain.Entidades;
using Urgencias.Domain.Enums;
using Xunit;

namespace Urgencias.Tests.CasosUso;

/// <summary>Pruebas de CU16: registrar consentimiento informado.</summary>
public sealed class RegistrarConsentimientoInformadoHandlerTests
{
    private readonly IIngresoUrgenciasRepositorio _ingresos = Substitute.For<IIngresoUrgenciasRepositorio>();
    private readonly IRegistroClinicoRepositorio _registroClinico = Substitute.For<IRegistroClinicoRepositorio>();
    private readonly IUsuarioActual _usuario = Substitute.For<IUsuarioActual>();

    public RegistrarConsentimientoInformadoHandlerTests()
    {
        _usuario.UsuarioId.Returns("med-01");
        _usuario.Nombre.Returns("Dra. Ana López");
        _usuario.Rol.Returns(RolesUrgencias.Medico);
        _registroClinico.AgregarConsentimientoInformadoAsync(
                Arg.Any<Guid>(), Arg.Any<ConsentimientoInformado>(), Arg.Any<CancellationToken>())
            .Returns(true);
    }

    private RegistrarConsentimientoInformadoHandler CrearHandler() => new(_ingresos, _registroClinico, _usuario);

    private IngresoUrgencias CrearIngreso(EstadoIngresoUrgencias estado = EstadoIngresoUrgencias.EnAtencion)
    {
        var ingreso = new IngresoUrgencias
        {
            Folio = "URG-20261211-80000006",
            PacienteUuid = Guid.NewGuid(),
            Estado = estado
        };

        _ingresos.ObtenerPorFolioAsync(ingreso.Folio, Arg.Any<CancellationToken>()).Returns(ingreso);
        return ingreso;
    }

    private static RegistrarConsentimientoInformadoCommand Comando(string folio) =>
        new(folio,
            "QX-APEND-01",
            "Apendicectomía abierta",
            "Riesgos: sangrado, infección, reacción a la anestesia. Beneficio: resolver la apendicitis.",
            AutorizaContingencias: true,
            OtorganteConsentimiento.Familiar,
            "María Pérez Gómez",
            "Luis Ramírez Soto",
            "Carmen Díaz Ruiz",
            Aceptado: true,
            FirmadoEnPapel: true,
            Parentesco: "Madre",
            MotivoNoFirmaPaciente: "Paciente inconsciente (Glasgow 8)");

    [Fact]
    public async Task Handle_IngresoEnAtencion_RegistraConElMedicoDelToken()
    {
        var ingreso = CrearIngreso();

        var resultado = await CrearHandler().Handle(Comando(ingreso.Folio), CancellationToken.None);

        Assert.True(resultado.Exito);
        var valor = resultado.Valor;
        Assert.NotNull(valor);
        Assert.True(valor.Aceptado);
        Assert.Null(valor.Aviso);

        await _registroClinico.Received(1).AgregarConsentimientoInformadoAsync(
            ingreso.Id,
            Arg.Is<ConsentimientoInformado>(c =>
                c.ClaveProcedimiento == "QX-APEND-01" &&
                c.Otorgante == OtorganteConsentimiento.Familiar &&
                c.Parentesco == "Madre" &&
                c.NombreMedico == "Dra. Ana López" &&
                c.RegistradoPor == "med-01" &&
                c.Institucion == "ISSSTE" &&
                c.Testigo1 == "Luis Ramírez Soto" &&
                c.Testigo2 == "Carmen Díaz Ruiz"),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_NoAceptado_SeRegistraConAviso()
    {
        var ingreso = CrearIngreso();

        var resultado = await CrearHandler().Handle(
            Comando(ingreso.Folio) with { Aceptado = false }, CancellationToken.None);

        Assert.True(resultado.Exito);
        var valor = resultado.Valor;
        Assert.NotNull(valor);
        Assert.False(valor.Aceptado);
        Assert.NotNull(valor.Aviso);
    }

    [Fact]
    public async Task Handle_ValoracionNoIniciadaOEgresado_NoRegistra()
    {
        var enEspera = CrearIngreso(EstadoIngresoUrgencias.EnEsperaDeAtencion);
        var resultado = await CrearHandler().Handle(Comando(enEspera.Folio), CancellationToken.None);
        Assert.Equal("VALORACION_NO_INICIADA", resultado.CodigoError);

        var egresado = CrearIngreso(EstadoIngresoUrgencias.Egresado);
        resultado = await CrearHandler().Handle(Comando(egresado.Folio), CancellationToken.None);
        Assert.Equal("INGRESO_NO_ACTIVO", resultado.CodigoError);

        await _registroClinico.DidNotReceiveWithAnyArgs().AgregarConsentimientoInformadoAsync(Guid.Empty, default!, default);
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
    public void Validator_ReglasDeLaNom004()
    {
        var validator = new RegistrarConsentimientoInformadoValidator();
        const string folio = "URG-20261211-1";

        Assert.True(validator.Validate(Comando(folio)).IsValid);

        // Familiar sin parentesco, o alguien distinto al paciente sin decir por qué no firma el paciente.
        Assert.False(validator.Validate(Comando(folio) with { Parentesco = null }).IsValid);
        Assert.False(validator.Validate(Comando(folio) with { MotivoNoFirmaPaciente = null }).IsValid);

        // Si firma el paciente no hace falta parentesco ni motivo.
        Assert.True(validator.Validate(Comando(folio) with
        {
            Otorgante = OtorganteConsentimiento.Paciente,
            Parentesco = null,
            MotivoNoFirmaPaciente = null
        }).IsValid);

        Assert.False(validator.Validate(Comando(folio) with { Testigo2 = "luis ramírez soto" }).IsValid);
        Assert.False(validator.Validate(Comando(folio) with { FirmadoEnPapel = false }).IsValid);
        Assert.False(validator.Validate(Comando(folio) with { RiesgosYBeneficios = "" }).IsValid);
        Assert.False(validator.Validate(Comando(folio) with { Otorgante = (OtorganteConsentimiento)9 }).IsValid);
    }
}
