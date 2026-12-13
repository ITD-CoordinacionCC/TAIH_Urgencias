using NSubstitute;
using Urgencias.Application.CasosUso.Imagenologia.SolicitarEstudioImagen;
using Urgencias.Application.CasosUso.Insumos.ActualizarSeguimientoInsumos;
using Urgencias.Application.CasosUso.Insumos.SolicitarInsumos;
using Urgencias.Application.CasosUso.Medicamentos.ValidarAlergias;
using Urgencias.Application.CasosUso.Sangre.SolicitarSangreEstabilizacion;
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
/// Ramas que faltaban en los casos de B que hablan con Banco de Sangre, Imagenología, Almacén y Expediente:
/// folio, egreso, paciente con UUID provisional o sin UUID, reintentos y escrituras que no se pudieron hacer.
/// </summary>
public sealed class RamasHandlersModulosExternosTests
{
    private const string Folio = "URG-20261213-00000701";

    private readonly IIngresoUrgenciasRepositorio _ingresos = Substitute.For<IIngresoUrgenciasRepositorio>();
    private readonly IRegistroClinicoRepositorio _registroClinico = Substitute.For<IRegistroClinicoRepositorio>();
    private readonly IRequisicionInsumosRepositorio _requisiciones = Substitute.For<IRequisicionInsumosRepositorio>();
    private readonly IBancoDeSangreCliente _banco = Substitute.For<IBancoDeSangreCliente>();
    private readonly IImagenologiaCliente _imagenologia = Substitute.For<IImagenologiaCliente>();
    private readonly IAlmacenCliente _almacen = Substitute.For<IAlmacenCliente>();
    private readonly IExpedienteClinicoCliente _expediente = Substitute.For<IExpedienteClinicoCliente>();
    private readonly IUsuarioActual _usuario = Substitute.For<IUsuarioActual>();

    public RamasHandlersModulosExternosTests()
    {
        _usuario.UsuarioId.Returns("med-01");
        _usuario.Rol.Returns(RolesUrgencias.Medico);
        _usuario.PersonalUuid.Returns((Guid?)Guid.NewGuid());

        _registroClinico.AgregarSolicitudSangreAsync(Arg.Any<Guid>(), Arg.Any<SolicitudSangreEstabilizacion>(), Arg.Any<CancellationToken>())
            .Returns(true);
        _registroClinico.AgregarSolicitudImagenAsync(Arg.Any<Guid>(), Arg.Any<SolicitudEstudioImagenRegistro>(), Arg.Any<CancellationToken>())
            .Returns(true);
        _banco.CrearSolicitudAsync(Arg.Any<SolicitudSangre>(), Arg.Any<CancellationToken>())
            .Returns(new AcuseSolicitudSangre("BS-0701", CodigosBancoSangre.EstadoRecibida));
        _imagenologia.CrearSolicitudAsync(Arg.Any<SolicitudEstudioImagen>(), Arg.Any<CancellationToken>())
            .Returns(new AcuseSolicitudEstudio("IMG-0701", CodigosImagenologia.EstadoSolicitada));
        _almacen.ObtenerCatalogoAsync(Arg.Any<CancellationToken>())
            .Returns(new List<InsumoCatalogoDto> { new("INS-GASA-10", "Gasa estéril 10 x 10 cm", "paquete") });
        _almacen.CrearSolicitudAsync(Arg.Any<SolicitudInsumosAlmacen>(), Arg.Any<CancellationToken>())
            .Returns(new AcuseSolicitudInsumos("ALM-0701", CodigosAlmacen.EstadoSolicitada));
    }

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
            UidTriageActual = Guid.NewGuid(),
            Estado = estado
        };
        _ingresos.ObtenerPorFolioAsync(Folio, Arg.Any<CancellationToken>()).Returns(ingreso);
        _ingresos.ObtenerPorFolioLecturaAsync(Folio, Arg.Any<CancellationToken>()).Returns(ingreso);
        return ingreso;
    }

    // ---------- CU15: sangre de estabilización ----------

    private SolicitarSangreEstabilizacionHandler HandlerSangre() => new(_ingresos, _registroClinico, _banco, _usuario);

    private static SolicitarSangreEstabilizacionCommand PedirSangre(int cantidad = 2, PrioridadSangre prioridad = PrioridadSangre.Urgente) =>
        new(Folio, ComponenteSanguineo.Eritrocitos, cantidad, prioridad);

    [Fact]
    public async Task Sangre_FolioInexistente_DevuelveFolioNoEncontrado()
    {
        _ingresos.ObtenerPorFolioAsync(Folio, Arg.Any<CancellationToken>()).Returns((IngresoUrgencias?)null);

        var resultado = await HandlerSangre().Handle(PedirSangre(), CancellationToken.None);

        Assert.Equal("FOLIO_NO_ENCONTRADO", resultado.CodigoError);
    }

    [Fact]
    public async Task Sangre_IngresoEgresado_DevuelveIngresoNoActivo()
    {
        CrearIngreso(EstadoIngresoUrgencias.Egresado);

        var resultado = await HandlerSangre().Handle(PedirSangre(), CancellationToken.None);

        Assert.Equal("INGRESO_NO_ACTIVO", resultado.CodigoError);
    }

    [Fact]
    public async Task Sangre_SoloConUuidProvisional_SeMandaConElProvisional()
    {
        var provisional = Guid.NewGuid();
        CrearIngreso(conUuid: false, uuidProvisional: provisional);

        var resultado = await HandlerSangre().Handle(PedirSangre(), CancellationToken.None);

        Assert.True(resultado.Exito);
        await _banco.Received(1).CrearSolicitudAsync(
            Arg.Is<SolicitudSangre>(s => s.UidPaciente == provisional), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Sangre_SinUuidNiProvisional_DevuelvePacienteSinUuid()
    {
        CrearIngreso(conUuid: false);

        var resultado = await HandlerSangre().Handle(PedirSangre(), CancellationToken.None);

        Assert.Equal("PACIENTE_SIN_UUID", resultado.CodigoError);
    }

    [Fact]
    public async Task Sangre_ComponenteConSolicitudCerrada_CreaUnaNueva()
    {
        var ingreso = CrearIngreso();
        ingreso.SolicitudesSangre.Add(new SolicitudSangreEstabilizacion
        {
            FolioBancoSangre = "BS-ANTERIOR",
            Componente = ComponenteSanguineo.Eritrocitos,
            Solicitadas = 2,
            EstadoBanco = CodigosBancoSangre.EstadoRechazada
        });

        var resultado = await HandlerSangre().Handle(PedirSangre(), CancellationToken.None);

        Assert.True(resultado.Exito);
        await _registroClinico.Received(1).AgregarSolicitudSangreAsync(
            ingreso.Id, Arg.Any<SolicitudSangreEstabilizacion>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Sangre_EgresadoMientrasSeGuardaba_NoSeMandaABanco()
    {
        var ingreso = CrearIngreso();
        _registroClinico.AgregarSolicitudSangreAsync(ingreso.Id, Arg.Any<SolicitudSangreEstabilizacion>(), Arg.Any<CancellationToken>())
            .Returns(false);

        var resultado = await HandlerSangre().Handle(PedirSangre(), CancellationToken.None);

        Assert.Equal("INGRESO_NO_ACTIVO", resultado.CodigoError);
        await _banco.DidNotReceiveWithAnyArgs().CrearSolicitudAsync(default!, default);
    }

    [Theory]
    [InlineData(3, PrioridadSangre.Urgente)]
    [InlineData(2, PrioridadSangre.Normal)]
    public async Task Sangre_PendienteConOtrosDatos_PideReintentarConLosMismos(int cantidad, PrioridadSangre prioridad)
    {
        var ingreso = CrearIngreso();
        ingreso.SolicitudesSangre.Add(new SolicitudSangreEstabilizacion
        {
            Componente = ComponenteSanguineo.Eritrocitos,
            Prioridad = PrioridadSangre.Urgente,
            Solicitadas = 2,
            EstadoBanco = CodigosBancoSangre.EstadoPendienteEnvio
        });

        var resultado = await HandlerSangre().Handle(PedirSangre(cantidad, prioridad), CancellationToken.None);

        Assert.Equal("SOLICITUD_SANGRE_PENDIENTE", resultado.CodigoError);
        await _banco.DidNotReceiveWithAnyArgs().CrearSolicitudAsync(default!, default);
    }

    // ---------- CU22: estudio de imagen ----------

    private SolicitarEstudioImagenHandler HandlerImagen() => new(_ingresos, _registroClinico, _imagenologia, _usuario);

    private static SolicitarEstudioImagenCommand PedirEstudio() => new(Folio, TipoEstudioImagen.Radiografia);

    [Fact]
    public async Task Imagen_FolioInexistente_DevuelveFolioNoEncontrado()
    {
        _ingresos.ObtenerPorFolioAsync(Folio, Arg.Any<CancellationToken>()).Returns((IngresoUrgencias?)null);

        var resultado = await HandlerImagen().Handle(PedirEstudio(), CancellationToken.None);

        Assert.Equal("FOLIO_NO_ENCONTRADO", resultado.CodigoError);
    }

    [Fact]
    public async Task Imagen_SoloConUuidProvisional_SeMandaConElProvisional()
    {
        var provisional = Guid.NewGuid();
        CrearIngreso(conUuid: false, uuidProvisional: provisional);

        var resultado = await HandlerImagen().Handle(PedirEstudio(), CancellationToken.None);

        Assert.True(resultado.Exito);
        await _imagenologia.Received(1).CrearSolicitudAsync(
            Arg.Is<SolicitudEstudioImagen>(s => s.PacienteUuid == provisional), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Imagen_SinUuidNiProvisional_DevuelvePacienteSinUuid()
    {
        CrearIngreso(conUuid: false);

        var resultado = await HandlerImagen().Handle(PedirEstudio(), CancellationToken.None);

        Assert.Equal("PACIENTE_SIN_UUID", resultado.CodigoError);
    }

    [Fact]
    public async Task Imagen_EgresadoMientrasSeGuardaba_NoSeMandaAImagenologia()
    {
        var ingreso = CrearIngreso();
        _registroClinico.AgregarSolicitudImagenAsync(ingreso.Id, Arg.Any<SolicitudEstudioImagenRegistro>(), Arg.Any<CancellationToken>())
            .Returns(false);

        var resultado = await HandlerImagen().Handle(PedirEstudio(), CancellationToken.None);

        Assert.Equal("INGRESO_NO_ACTIVO", resultado.CodigoError);
        await _imagenologia.DidNotReceiveWithAnyArgs().CrearSolicitudAsync(default!, default);
    }

    // ---------- CU21: requisición de insumos ----------

    private SolicitarInsumosHandler HandlerInsumos() => new(_requisiciones, _ingresos, _almacen, _usuario);

    private static SolicitarInsumosCommand PedirInsumos(string? folioIngreso = null, Guid? borradorId = null) =>
        new(PrioridadInsumos.Normal, [new PartidaSolicitudInsumo("INS-GASA-10", 2)], folioIngreso, borradorId);

    [Fact]
    public async Task Insumos_ReintentoDeBorradorPendiente_LoReenviaSinGuardarOtro()
    {
        var borrador = Guid.NewGuid();
        var pendiente = new RequisicionInsumos
        {
            Id = borrador,
            Prioridad = PrioridadInsumos.Normal,
            EstadoAlmacen = CodigosAlmacen.EstadoPendienteEnvio,
            Partidas = [new PartidaRequisicion { Clave = "INS-GASA-10", Nombre = "Gasa", Unidad = "paquete", Solicitada = 2, Pendiente = 2 }]
        };
        _requisiciones.ObtenerPorIdAsync(borrador, Arg.Any<CancellationToken>()).Returns(pendiente);

        var resultado = await HandlerInsumos().Handle(PedirInsumos(borradorId: borrador), CancellationToken.None);

        Assert.True(resultado.Exito);
        Assert.Equal("ALM-0701", resultado.Valor?.FolioAlmacen);
        await _requisiciones.DidNotReceiveWithAnyArgs().AgregarAsync(default!, default);
        await _almacen.Received(1).CrearSolicitudAsync(
            Arg.Is<SolicitudInsumosAlmacen>(s => s.BorradorId == borrador), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Insumos_FolioDeIngresoInexistente_DevuelveFolioNoEncontrado()
    {
        _ingresos.ObtenerPorFolioAsync(Folio, Arg.Any<CancellationToken>()).Returns((IngresoUrgencias?)null);

        var resultado = await HandlerInsumos().Handle(PedirInsumos(Folio), CancellationToken.None);

        Assert.Equal("FOLIO_NO_ENCONTRADO", resultado.CodigoError);
    }

    [Fact]
    public async Task Insumos_ConIngresoActivoYUsuarioSinRol_SeGuardaLigadaAlFolio()
    {
        CrearIngreso();
        _usuario.Rol.Returns((string?)null);
        RequisicionInsumos? guardada = null;
        _requisiciones
            .When(r => r.AgregarAsync(Arg.Any<RequisicionInsumos>(), Arg.Any<CancellationToken>()))
            .Do(c => guardada = c.Arg<RequisicionInsumos>());

        var resultado = await HandlerInsumos().Handle(PedirInsumos($"  {Folio}  "), CancellationToken.None);

        Assert.True(resultado.Exito);
        Assert.NotNull(guardada);
        Assert.Equal(Folio, guardada.FolioIngreso);
        Assert.Equal(string.Empty, guardada.RolSolicitante);
    }

    // ---------- CU21: seguimiento ----------

    [Fact]
    public async Task Seguimiento_RequisicionInexistente_NoConsultaAAlmacen()
    {
        _requisiciones.ObtenerPorFolioAlmacenAsync("ALM-0701", Arg.Any<CancellationToken>()).Returns((RequisicionInsumos?)null);

        var resultado = await new ActualizarSeguimientoInsumosHandler(_requisiciones, _almacen)
            .Handle(new ActualizarSeguimientoInsumosCommand("ALM-0701"), CancellationToken.None);

        Assert.Equal("REQUISICION_NO_ENCONTRADA", resultado.CodigoError);
        await _almacen.DidNotReceiveWithAnyArgs().ConsultarSeguimientoAsync(default!, default);
    }

    [Fact]
    public async Task Seguimiento_AlmacenNoReconoceElFolio_DevuelveNoEncontrada()
    {
        _requisiciones.ObtenerPorFolioAlmacenAsync("ALM-0701", Arg.Any<CancellationToken>())
            .Returns(new RequisicionInsumos { FolioAlmacen = "ALM-0701", EstadoAlmacen = CodigosAlmacen.EstadoSolicitada });
        _almacen.ConsultarSeguimientoAsync("ALM-0701", Arg.Any<CancellationToken>()).Returns((SeguimientoInsumosDto?)null);

        var resultado = await new ActualizarSeguimientoInsumosHandler(_requisiciones, _almacen)
            .Handle(new ActualizarSeguimientoInsumosCommand("ALM-0701"), CancellationToken.None);

        Assert.Equal("REQUISICION_NO_ENCONTRADA", resultado.CodigoError);
    }

    // ---------- CU18: validar alergias ----------

    [Fact]
    public async Task Alergias_SoloConUuidProvisional_ConsultaElExpedienteDelProvisional()
    {
        var provisional = Guid.NewGuid();
        CrearIngreso(conUuid: false, uuidProvisional: provisional);

        var resultado = await new ValidarAlergiasHandler(_ingresos, _expediente)
            .Handle(new ValidarAlergiasQuery(Folio, "Ketorolaco"), CancellationToken.None);

        Assert.True(resultado.Exito);
        await _expediente.Received(1).BuscarPacientePorUuidAsync(provisional, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Alergias_SinUuidNiProvisional_AvisaQueNoSeVerificaron()
    {
        CrearIngreso(conUuid: false);

        var resultado = await new ValidarAlergiasHandler(_ingresos, _expediente)
            .Handle(new ValidarAlergiasQuery(Folio, "Ketorolaco"), CancellationToken.None);

        Assert.True(resultado.Exito);
        var valor = resultado.Valor;
        Assert.NotNull(valor);
        Assert.False(valor.Verificado);
        Assert.Contains("UUID", valor.Aviso);
        await _expediente.DidNotReceiveWithAnyArgs().BuscarPacientePorUuidAsync(Guid.Empty, CancellationToken.None);
    }
}
