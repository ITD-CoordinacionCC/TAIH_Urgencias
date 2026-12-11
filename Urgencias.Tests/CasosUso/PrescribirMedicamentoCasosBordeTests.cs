using System.Net;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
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

/// <summary>
/// CU19: casos borde de la prescripción (folio, UUID del paciente, reintentos con borradorId y respuestas de Farmacia).
/// </summary>
public sealed class PrescribirMedicamentoCasosBordeTests
{
    private const string Folio = "URG-20261211-00000501";
    private const string Paracetamol = "SIM-MED-001";
    private const string Penicilina = "SIM-MED-006";
    private const string FolioFarmacia = "FAR-SIM-000000000501";

    private readonly IIngresoUrgenciasRepositorio _ingresos = Substitute.For<IIngresoUrgenciasRepositorio>();
    private readonly IRegistroClinicoRepositorio _registroClinico = Substitute.For<IRegistroClinicoRepositorio>();
    private readonly IFarmaciaCliente _farmacia = Substitute.For<IFarmaciaCliente>();
    private readonly IExpedienteClinicoCliente _expediente = Substitute.For<IExpedienteClinicoCliente>();
    private readonly IUsuarioActual _usuario = Substitute.For<IUsuarioActual>();

    private RecetaUrgencias? _recetaGuardada;

    public PrescribirMedicamentoCasosBordeTests()
    {
        _usuario.UsuarioId.Returns("med-01");
        _usuario.Rol.Returns(RolesUrgencias.Medico);

        _farmacia.BuscarEnCuadroBasicoAsync(Paracetamol, Arg.Any<CancellationToken>())
            .Returns(new MedicamentoCuadroBasico(Paracetamol, "Paracetamol 500 mg, tableta"));
        _farmacia.BuscarEnCuadroBasicoAsync(Penicilina, Arg.Any<CancellationToken>())
            .Returns(new MedicamentoCuadroBasico(Penicilina, "Bencilpenicilina procaínica 800 000 UI, suspensión inyectable"));
        FarmaciaResponde(CodigosFarmacia.EstadoListaParaRecoger);

        _registroClinico.AgregarRecetaAsync(Arg.Any<Guid>(), Arg.Any<RecetaUrgencias>(), Arg.Any<CancellationToken>())
            .Returns(true)
            .AndDoes(ci => _recetaGuardada = ci.Arg<RecetaUrgencias>());
    }

    private PrescribirMedicamentoHandler CrearHandler() =>
        new(_ingresos, _registroClinico, _farmacia, _expediente, _usuario);

    private void FarmaciaResponde(string estado, string? mensaje = null) =>
        _farmacia.EnviarRecetaAsync(Arg.Any<SolicitudMedicamento>(), Arg.Any<CancellationToken>())
            .Returns(ci => new AcuseRecetaFarmacia(
                FolioFarmacia,
                estado,
                ci.Arg<SolicitudMedicamento>().Partidas
                    .Select(p => new PartidaSurtidaFarmacia(p.ClaveCuadroBasico, p.Cantidad, p.Cantidad))
                    .ToList(),
                mensaje));

    private IngresoUrgencias CrearIngreso(
        EstadoIngresoUrgencias estado = EstadoIngresoUrgencias.EnAtencion,
        bool conUuid = true,
        Guid? uuidProvisional = null)
    {
        var ingreso = new IngresoUrgencias
        {
            Folio = Folio,
            PacienteUuid = conUuid ? Guid.NewGuid() : Guid.Empty,
            PacienteUuidProvisional = uuidProvisional,
            Estado = estado
        };

        _ingresos.ObtenerPorFolioAsync(Folio, Arg.Any<CancellationToken>()).Returns(ingreso);
        return ingreso;
    }

    private void ConAlergias(Guid pacienteUuid, params string[] alergias) =>
        _expediente.BuscarPacientePorUuidAsync(pacienteUuid, Arg.Any<CancellationToken>())
            .Returns(new ExpedientePacienteDto(
                pacienteUuid, "Paciente de prueba", null, 40, "M", null, null, null, alergias, []));

    private static PrescribirMedicamentoCommand Comando(
        string clave = Paracetamol,
        string? indicaciones = "Tomar con alimentos",
        bool confirmar = false,
        string? justificacion = null,
        Guid? borradorId = null) =>
        new(Folio,
            [new PartidaPrescripcion(clave, "500 mg", ViaAdministracion.Oral, "cada 8 horas", 9)],
            indicaciones,
            confirmar,
            justificacion,
            borradorId);

    private static RecetaUrgencias RecetaPrevia(Guid id, string estadoFarmacia) => new()
    {
        Id = id,
        Partidas =
        [
            new PartidaReceta
            {
                ClaveCuadroBasico = Paracetamol,
                Descripcion = "Paracetamol 500 mg, tableta",
                Dosis = "500 mg",
                Via = ViaAdministracion.Oral,
                Frecuencia = "cada 8 horas",
                Cantidad = 9
            }
        ],
        EstadoFarmacia = estadoFarmacia
    };

    // ---------- Validaciones del ingreso ----------

    [Fact]
    public async Task Handle_FolioInexistente_DevuelveFolioNoEncontrado()
    {
        _ingresos.ObtenerPorFolioAsync(Folio, Arg.Any<CancellationToken>()).Returns((IngresoUrgencias?)null);

        var resultado = await CrearHandler().Handle(Comando(), CancellationToken.None);

        Assert.Equal("FOLIO_NO_ENCONTRADO", resultado.CodigoError);
    }

    [Fact]
    public async Task Handle_IngresoEgresado_DevuelveIngresoNoActivo()
    {
        CrearIngreso(EstadoIngresoUrgencias.Egresado);

        var resultado = await CrearHandler().Handle(Comando(), CancellationToken.None);

        Assert.Equal("INGRESO_NO_ACTIVO", resultado.CodigoError);
        await _registroClinico.DidNotReceiveWithAnyArgs().AgregarRecetaAsync(Guid.Empty, default!, default);
    }

    [Fact]
    public async Task Handle_SinUuidNiProvisional_DevuelvePacienteSinUuid()
    {
        CrearIngreso(conUuid: false);

        var resultado = await CrearHandler().Handle(Comando(), CancellationToken.None);

        Assert.Equal("PACIENTE_SIN_UUID", resultado.CodigoError);
        await _farmacia.DidNotReceiveWithAnyArgs().BuscarEnCuadroBasicoAsync(default!, default);
    }

    [Fact]
    public async Task Handle_SoloUuidProvisional_LaRecetaSeMandaConElProvisional()
    {
        var provisional = Guid.NewGuid();
        CrearIngreso(conUuid: false, uuidProvisional: provisional);

        var resultado = await CrearHandler().Handle(Comando(), CancellationToken.None);

        Assert.True(resultado.Exito);
        await _farmacia.Received(1).EnviarRecetaAsync(
            Arg.Is<SolicitudMedicamento>(s => s.PacienteUuid == provisional),
            Arg.Any<CancellationToken>());
    }

    // ---------- Cuadro Básico y guardado ----------

    [Fact]
    public async Task Handle_FarmaciaNoRespondeAlBuscarLaClave_NoGuardaNada()
    {
        CrearIngreso();
        _farmacia.BuscarEnCuadroBasicoAsync(Paracetamol, Arg.Any<CancellationToken>())
            .ThrowsAsync(new TimeoutException("sin respuesta"));

        var resultado = await CrearHandler().Handle(Comando(), CancellationToken.None);

        Assert.Equal("FARMACIA_NO_DISPONIBLE", resultado.CodigoError);
        await _registroClinico.DidNotReceiveWithAnyArgs().AgregarRecetaAsync(Guid.Empty, default!, default);
    }

    [Fact]
    public async Task Handle_EgresadoMientrasSeGuardaba_NoSeMandaAFarmacia()
    {
        CrearIngreso();
        _registroClinico.AgregarRecetaAsync(Arg.Any<Guid>(), Arg.Any<RecetaUrgencias>(), Arg.Any<CancellationToken>())
            .Returns(false);

        var resultado = await CrearHandler().Handle(Comando(), CancellationToken.None);

        Assert.Equal("INGRESO_NO_ACTIVO", resultado.CodigoError);
        await _farmacia.DidNotReceiveWithAnyArgs().EnviarRecetaAsync(default!, default);
    }

    [Fact]
    public async Task Handle_BorradorNuevoEIndicacionesEnBlanco_UsaElBorradorComoIdYSinIndicaciones()
    {
        CrearIngreso();
        var borrador = Guid.NewGuid();

        var resultado = await CrearHandler().Handle(Comando(indicaciones: "   ", borradorId: borrador), CancellationToken.None);

        Assert.True(resultado.Exito);
        Assert.NotNull(_recetaGuardada);
        Assert.Equal(borrador, _recetaGuardada.Id);
        Assert.Null(_recetaGuardada.Indicaciones);
    }

    [Fact]
    public async Task Handle_AlergiaConfirmadaSinJustificacion_GuardaSinJustificacionYAvisa()
    {
        var ingreso = CrearIngreso();
        ConAlergias(ingreso.PacienteUuid, "Penicilina");

        var resultado = await CrearHandler().Handle(Comando(Penicilina, confirmar: true), CancellationToken.None);

        Assert.True(resultado.Exito);
        var valor = resultado.Valor;
        Assert.NotNull(valor);
        Assert.Contains(valor.Avisos, a => a.StartsWith("Prescrito pese a alergia", StringComparison.Ordinal));
        Assert.NotNull(_recetaGuardada);
        Assert.Null(_recetaGuardada.JustificacionAlergia);
    }

    // ---------- Respuestas de Farmacia ----------

    [Fact]
    public async Task Handle_FarmaciaContestaRechazada_DevuelveRechazoConSuMensaje()
    {
        CrearIngreso();
        FarmaciaResponde(CodigosFarmacia.EstadoRechazada, "Clave suspendida temporalmente");

        var resultado = await CrearHandler().Handle(Comando(), CancellationToken.None);

        Assert.Equal("FARMACIA_RECHAZO_RECETA", resultado.CodigoError);
        Assert.Contains("Clave suspendida temporalmente", resultado.MensajeError);
    }

    [Fact]
    public async Task Handle_FarmaciaSurteParcialConVale_AvisaDelVale()
    {
        CrearIngreso();
        FarmaciaResponde(CodigosFarmacia.EstadoParcialConVale);

        var resultado = await CrearHandler().Handle(Comando(), CancellationToken.None);

        Assert.True(resultado.Exito);
        var valor = resultado.Valor;
        Assert.NotNull(valor);
        Assert.Equal(CodigosFarmacia.EstadoParcialConVale, valor.EstadoFarmacia);
        Assert.Contains(valor.Avisos, a => a.Contains("vale", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Handle_FarmaciaRechazaLosDatos_MarcaLaRecetaComoRechazada()
    {
        var ingreso = CrearIngreso();
        _farmacia.EnviarRecetaAsync(Arg.Any<SolicitudMedicamento>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new HttpRequestException("Clave no surtible", null, HttpStatusCode.UnprocessableEntity));

        var resultado = await CrearHandler().Handle(Comando(), CancellationToken.None);

        Assert.Equal("FARMACIA_RECHAZO_RECETA", resultado.CodigoError);
        Assert.NotNull(_recetaGuardada);
        await _registroClinico.Received(1).ActualizarEstadoRecetaAsync(
            ingreso.Id,
            _recetaGuardada.Id,
            null,
            CodigosFarmacia.EstadoRechazada,
            "Clave no surtible",
            Arg.Any<IReadOnlyList<PartidaSurtida>>(),
            Arg.Any<DateTimeOffset>(),
            Arg.Any<CancellationToken>());
    }

    // ---------- Reintentos con borradorId ----------

    [Fact]
    public async Task Handle_ReintentoDeRecetaYaEnviada_NoLaVuelveAMandar()
    {
        var ingreso = CrearIngreso();
        var borrador = Guid.NewGuid();
        ingreso.Recetas.Add(RecetaPrevia(borrador, CodigosFarmacia.EstadoListaParaRecoger));

        var resultado = await CrearHandler().Handle(Comando(borradorId: borrador), CancellationToken.None);

        Assert.True(resultado.Exito);
        var valor = resultado.Valor;
        Assert.NotNull(valor);
        Assert.Equal(borrador, valor.RecetaId);
        Assert.Contains(valor.Avisos, a => a.Contains("ya estaba registrada", StringComparison.Ordinal));
        await _farmacia.DidNotReceiveWithAnyArgs().EnviarRecetaAsync(default!, default);
        await _registroClinico.DidNotReceiveWithAnyArgs().AgregarRecetaAsync(Guid.Empty, default!, default);
    }

    [Fact]
    public async Task Handle_ReintentoDeRecetaPendiente_LaReenviaSinGuardarOtra()
    {
        var ingreso = CrearIngreso();
        var borrador = Guid.NewGuid();
        ingreso.Recetas.Add(RecetaPrevia(borrador, CodigosFarmacia.EstadoPendienteEnvio));

        var resultado = await CrearHandler().Handle(Comando(borradorId: borrador), CancellationToken.None);

        Assert.True(resultado.Exito);
        var valor = resultado.Valor;
        Assert.NotNull(valor);
        Assert.Equal(FolioFarmacia, valor.FolioFarmacia);
        Assert.False(valor.PendienteEnvio);
        await _farmacia.Received(1).EnviarRecetaAsync(
            Arg.Is<SolicitudMedicamento>(s => s.ClaveOrigen == borrador),
            Arg.Any<CancellationToken>());
        await _registroClinico.DidNotReceiveWithAnyArgs().AgregarRecetaAsync(Guid.Empty, default!, default);
    }
}
