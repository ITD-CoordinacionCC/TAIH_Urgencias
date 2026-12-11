using NSubstitute;
using Urgencias.Application.CasosUso.Medicamentos.PrescribirMedicamento;
using Urgencias.Application.Comun.Seguridad;
using Urgencias.Application.ModulosExternos;
using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Application.Repositorios;
using Urgencias.Domain.Comun;
using Urgencias.Domain.Constantes;
using Urgencias.Domain.Entidades;
using Urgencias.Domain.Enums;
using Xunit;

namespace Urgencias.Tests.CasosUso;

/// <summary>Pruebas de CU19: prescribir medicamento (Farmacia simulada).</summary>
public sealed class PrescribirMedicamentoHandlerTests
{
    private const string Paracetamol = "SIM-MED-001";
    private const string Penicilina = "SIM-MED-006";

    private readonly IIngresoUrgenciasRepositorio _ingresos = Substitute.For<IIngresoUrgenciasRepositorio>();
    private readonly IRegistroClinicoRepositorio _registroClinico = Substitute.For<IRegistroClinicoRepositorio>();
    private readonly IFarmaciaCliente _farmacia = Substitute.For<IFarmaciaCliente>();
    private readonly IExpedienteClinicoCliente _expediente = Substitute.For<IExpedienteClinicoCliente>();
    private readonly IUsuarioActual _usuario = Substitute.For<IUsuarioActual>();

    private RecetaUrgencias? _recetaGuardada;
    private string? _estadoAlGuardar;

    public PrescribirMedicamentoHandlerTests()
    {
        _usuario.UsuarioId.Returns("med-01");
        _usuario.Rol.Returns(RolesUrgencias.Medico);

        _farmacia.BuscarEnCuadroBasicoAsync(Paracetamol, Arg.Any<CancellationToken>())
            .Returns(new MedicamentoCuadroBasico(Paracetamol, "Paracetamol 500 mg, tableta"));
        _farmacia.BuscarEnCuadroBasicoAsync(Penicilina, Arg.Any<CancellationToken>())
            .Returns(new MedicamentoCuadroBasico(Penicilina, "Bencilpenicilina procaínica 800 000 UI, suspensión inyectable"));
        _farmacia.EnviarRecetaAsync(Arg.Any<SolicitudMedicamento>(), Arg.Any<CancellationToken>())
            .Returns(ci => new AcuseRecetaFarmacia(
                "FAR-SIM-000000000001",
                CodigosFarmacia.EstadoListaParaRecoger,
                ci.Arg<SolicitudMedicamento>().Partidas
                    .Select(p => new PartidaSurtidaFarmacia(p.ClaveCuadroBasico, p.Cantidad, p.Cantidad))
                    .ToList(),
                null));

        // Se captura el estado al momento de guardar: el handler cambia la receta después de enviarla.
        _registroClinico.AgregarRecetaAsync(Arg.Any<Guid>(), Arg.Any<RecetaUrgencias>(), Arg.Any<CancellationToken>())
            .Returns(true)
            .AndDoes(ci =>
            {
                _recetaGuardada = ci.Arg<RecetaUrgencias>();
                _estadoAlGuardar = _recetaGuardada.EstadoFarmacia;
            });
    }

    private PrescribirMedicamentoHandler CrearHandler() =>
        new(_ingresos, _registroClinico, _farmacia, _expediente, _usuario);

    private IngresoUrgencias CrearIngreso(EstadoIngresoUrgencias estado = EstadoIngresoUrgencias.EnAtencion)
    {
        var ingreso = new IngresoUrgencias
        {
            Folio = "URG-20261211-80000003",
            PacienteUuid = Guid.NewGuid(),
            Estado = estado
        };

        _ingresos.ObtenerPorFolioAsync(ingreso.Folio, Arg.Any<CancellationToken>()).Returns(ingreso);
        return ingreso;
    }

    private void ConAlergias(Guid pacienteUuid, params string[] alergias) =>
        _expediente.BuscarPacientePorUuidAsync(pacienteUuid, Arg.Any<CancellationToken>())
            .Returns(new ExpedientePacienteDto(
                pacienteUuid, "Paciente de prueba", null, 40, "M", null, null, null, alergias, []));

    private static PrescribirMedicamentoCommand Comando(
        string folio,
        string clave = Paracetamol,
        bool confirmar = false,
        string? justificacion = null) =>
        new(folio,
            [new PartidaPrescripcion(clave, "500 mg", ViaAdministracion.Oral, "cada 8 horas", 9)],
            "Tomar con alimentos",
            confirmar,
            justificacion);

    [Fact]
    public async Task Handle_SinAlergias_GuardaPendienteYEnviaAFarmacia()
    {
        var ingreso = CrearIngreso();
        ConAlergias(ingreso.PacienteUuid, "Látex");

        var resultado = await CrearHandler().Handle(Comando(ingreso.Folio), CancellationToken.None);

        Assert.True(resultado.Exito);
        var valor = resultado.Valor;
        Assert.NotNull(valor);
        Assert.Equal(CodigosFarmacia.EstadoListaParaRecoger, valor.EstadoFarmacia);
        Assert.False(valor.PendienteEnvio);
        Assert.True(valor.AlergiasVerificadas);
        Assert.Equal(9, Assert.Single(valor.Partidas).Surtida);

        // Se guardó ANTES de enviar, con estado pendiente.
        Assert.Equal(CodigosFarmacia.EstadoPendienteEnvio, _estadoAlGuardar);
        await _registroClinico.Received(1).ActualizarEstadoRecetaAsync(
            ingreso.Id, valor.RecetaId, "FAR-SIM-000000000001", CodigosFarmacia.EstadoListaParaRecoger,
            null, Arg.Any<IReadOnlyList<PartidaSurtida>>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_AlergiaSinConfirmar_BloqueaYNoGuarda()
    {
        var ingreso = CrearIngreso();
        ConAlergias(ingreso.PacienteUuid, "Penicilina");

        var resultado = await CrearHandler().Handle(Comando(ingreso.Folio, Penicilina), CancellationToken.None);

        Assert.False(resultado.Exito);
        Assert.Equal("ALERGIA_DETECTADA", resultado.CodigoError);
        await _registroClinico.DidNotReceiveWithAnyArgs().AgregarRecetaAsync(Guid.Empty, default!, default);
        await _farmacia.DidNotReceiveWithAnyArgs().EnviarRecetaAsync(default!, default);
    }

    [Fact]
    public async Task Handle_AlergiaConfirmada_GuardaLaJustificacion()
    {
        var ingreso = CrearIngreso();
        ConAlergias(ingreso.PacienteUuid, "Penicilina");

        var resultado = await CrearHandler().Handle(
            Comando(ingreso.Folio, Penicilina, confirmar: true, justificacion: "Sin alternativa disponible; se vigila al paciente."),
            CancellationToken.None);

        Assert.True(resultado.Exito);
        Assert.NotNull(_recetaGuardada);
        Assert.Equal("Penicilina", Assert.Single(_recetaGuardada.AlergiasCoincidentes));
        Assert.Equal("Sin alternativa disponible; se vigila al paciente.", _recetaGuardada.JustificacionAlergia);
    }

    [Fact]
    public async Task Handle_ExpedienteNoResponde_PermiteYMarcaNoVerificadas()
    {
        var ingreso = CrearIngreso();
        _expediente.BuscarPacientePorUuidAsync(ingreso.PacienteUuid, Arg.Any<CancellationToken>())
            .Returns(Task.FromException<ExpedientePacienteDto?>(new HttpRequestException("Expediente caído")));

        var resultado = await CrearHandler().Handle(Comando(ingreso.Folio), CancellationToken.None);

        Assert.True(resultado.Exito);
        var valor = resultado.Valor;
        Assert.NotNull(valor);
        Assert.False(valor.AlergiasVerificadas);
        Assert.NotEmpty(valor.Avisos);
        Assert.NotNull(_recetaGuardada);
        Assert.False(_recetaGuardada.AlergiasVerificadas);
    }

    [Fact]
    public async Task Handle_ClaveFueraDelCuadroBasico_DevuelveError()
    {
        var ingreso = CrearIngreso();
        _farmacia.BuscarEnCuadroBasicoAsync("NO-EXISTE", Arg.Any<CancellationToken>()).Returns((MedicamentoCuadroBasico?)null);

        var resultado = await CrearHandler().Handle(Comando(ingreso.Folio, "NO-EXISTE"), CancellationToken.None);

        Assert.False(resultado.Exito);
        Assert.Equal("CLAVE_NO_EN_CUADRO_BASICO", resultado.CodigoError);
    }

    [Fact]
    public async Task Handle_FarmaciaNoResponde_QuedaPendienteSinError()
    {
        var ingreso = CrearIngreso();
        ConAlergias(ingreso.PacienteUuid);
        _farmacia.EnviarRecetaAsync(Arg.Any<SolicitudMedicamento>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException<AcuseRecetaFarmacia>(new HttpRequestException("Farmacia caída")));

        var resultado = await CrearHandler().Handle(Comando(ingreso.Folio), CancellationToken.None);

        Assert.True(resultado.Exito);
        var valor = resultado.Valor;
        Assert.NotNull(valor);
        Assert.True(valor.PendienteEnvio);
        Assert.Equal(CodigosFarmacia.EstadoPendienteEnvio, valor.EstadoFarmacia);
        await _registroClinico.DidNotReceiveWithAnyArgs().ActualizarEstadoRecetaAsync(
            Guid.Empty, Guid.Empty, default, default!, default, default!, default, default);
    }

    [Fact]
    public async Task Handle_ValoracionNoIniciada_DevuelveError()
    {
        var ingreso = CrearIngreso(EstadoIngresoUrgencias.EnEsperaDeAtencion);

        var resultado = await CrearHandler().Handle(Comando(ingreso.Folio), CancellationToken.None);

        Assert.False(resultado.Exito);
        Assert.Equal("VALORACION_NO_INICIADA", resultado.CodigoError);
    }

    [Fact]
    public void Validator_PartidasJustificacionYCantidad()
    {
        var validator = new PrescribirMedicamentoValidator();
        const string folio = "URG-20261211-1";

        Assert.True(validator.Validate(Comando(folio)).IsValid);
        Assert.False(validator.Validate(Comando(folio) with { Partidas = [] }).IsValid);
        Assert.False(validator.Validate(Comando(folio, confirmar: true)).IsValid);
        Assert.True(validator.Validate(Comando(folio, confirmar: true, justificacion: "Sin alternativa")).IsValid);

        var repetida = new PartidaPrescripcion(Paracetamol, "500 mg", ViaAdministracion.Oral, "cada 8 horas", 9);
        Assert.False(validator.Validate(Comando(folio) with { Partidas = [repetida, repetida] }).IsValid);
        Assert.False(validator.Validate(Comando(folio) with { Partidas = [repetida with { Cantidad = 0 }] }).IsValid);
        Assert.False(validator.Validate(Comando(folio) with { Partidas = [repetida with { Dosis = "" }] }).IsValid);
    }
}
