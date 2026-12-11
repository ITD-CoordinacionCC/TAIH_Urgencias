using System.Net;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Urgencias.Application.CasosUso.Insumos.ActualizarSeguimientoInsumos;
using Urgencias.Application.CasosUso.Insumos.ConfirmarRecepcionInsumos;
using Urgencias.Application.CasosUso.Insumos.SolicitarInsumos;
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

/// <summary>Pruebas de CU21: requisiciones de insumos a Almacén.</summary>
public sealed class InsumosHandlerTests
{
    private readonly IRequisicionInsumosRepositorio _requisiciones = Substitute.For<IRequisicionInsumosRepositorio>();
    private readonly IIngresoUrgenciasRepositorio _ingresos = Substitute.For<IIngresoUrgenciasRepositorio>();
    private readonly IAlmacenCliente _almacen = Substitute.For<IAlmacenCliente>();
    private readonly IUsuarioActual _usuario = Substitute.For<IUsuarioActual>();

    public InsumosHandlerTests()
    {
        _usuario.UsuarioId.Returns("enf-01");
        _usuario.Rol.Returns(RolesUrgencias.Enfermeria);
        _almacen.ObtenerCatalogoAsync(Arg.Any<CancellationToken>()).Returns(
            new List<InsumoCatalogoDto>
            {
                new("INS-GASA-10", "Gasa estéril 10 x 10 cm", "paquete"),
                new("INS-SUT-30", "Sutura de nylon 3-0", "sobre")
            });
    }

    private SolicitarInsumosHandler CrearHandlerSolicitud() => new(_requisiciones, _ingresos, _almacen, _usuario);

    private static SolicitarInsumosCommand Pedir(string? folioIngreso = null, Guid? borradorId = null) =>
        new(PrioridadInsumos.Urgente,
            [new PartidaSolicitudInsumo("ins-gasa-10", 10), new PartidaSolicitudInsumo("INS-SUT-30", 3)],
            folioIngreso,
            borradorId);

    private static RequisicionInsumos CrearRequisicion(string estado = CodigosAlmacen.EstadoSolicitada) => new()
    {
        FolioAlmacen = "ALM-0001",
        Prioridad = PrioridadInsumos.Normal,
        EstadoAlmacen = estado,
        Partidas =
        [
            new PartidaRequisicion { Clave = "INS-GASA-10", Nombre = "Gasa", Unidad = "paquete", Solicitada = 10, Pendiente = 10 },
            new PartidaRequisicion { Clave = "INS-SUT-30", Nombre = "Sutura", Unidad = "sobre", Solicitada = 3, Pendiente = 3 }
        ]
    };

    [Fact]
    public async Task Solicitar_AlmacenRecibe_GuardaAntesDeEnviarConNombresDelCatalogo()
    {
        _almacen.CrearSolicitudAsync(Arg.Any<SolicitudInsumosAlmacen>(), Arg.Any<CancellationToken>())
            .Returns(new AcuseSolicitudInsumos("ALM-0001", CodigosAlmacen.EstadoSolicitada));
        string? estadoAlGuardar = null;
        _requisiciones
            .When(r => r.AgregarAsync(Arg.Any<RequisicionInsumos>(), Arg.Any<CancellationToken>()))
            .Do(c => estadoAlGuardar = c.Arg<RequisicionInsumos>().EstadoAlmacen);

        var resultado = await CrearHandlerSolicitud().Handle(Pedir(), CancellationToken.None);

        Assert.True(resultado.Exito);
        Assert.Equal("ALM-0001", resultado.Valor!.FolioAlmacen);
        Assert.Equal("URGENTE", resultado.Valor.Prioridad);
        Assert.False(resultado.Valor.PendienteEnvio);
        Assert.Equal("Gasa estéril 10 x 10 cm", resultado.Valor.Partidas[0].Nombre);
        Assert.Equal("INS-GASA-10", resultado.Valor.Partidas[0].Clave);
        Assert.Equal(CodigosAlmacen.EstadoPendienteEnvio, estadoAlGuardar);

        Received.InOrder(() =>
        {
            _requisiciones.AgregarAsync(
                Arg.Is<RequisicionInsumos>(r => r.Partidas.Count == 2),
                Arg.Any<CancellationToken>());
            _almacen.CrearSolicitudAsync(
                Arg.Is<SolicitudInsumosAlmacen>(s => s.Partidas.Count == 2 && s.Prioridad == PrioridadInsumos.Urgente),
                Arg.Any<CancellationToken>());
            _requisiciones.RegistrarResultadoEnvioAsync(
                Arg.Any<Guid>(), "ALM-0001", CodigosAlmacen.EstadoSolicitada, Arg.Any<CancellationToken>());
        });
    }

    [Fact]
    public async Task Solicitar_ClaveFueraDelCatalogo_NoSeGuardaNiSeManda()
    {
        var resultado = await CrearHandlerSolicitud().Handle(
            new SolicitarInsumosCommand(PrioridadInsumos.Normal, [new PartidaSolicitudInsumo("INS-NO-EXISTE", 1)]),
            CancellationToken.None);

        Assert.False(resultado.Exito);
        Assert.Equal("INSUMO_NO_ENCONTRADO", resultado.CodigoError);
        await _requisiciones.DidNotReceiveWithAnyArgs().AgregarAsync(default!, default);
        await _almacen.DidNotReceiveWithAnyArgs().CrearSolicitudAsync(default!, default);
    }

    [Fact]
    public async Task Solicitar_IngresoEgresado_DevuelveIngresoNoActivo()
    {
        var ingreso = new IngresoUrgencias { Folio = "URG-20261210-70000001", Estado = EstadoIngresoUrgencias.Egresado };
        _ingresos.ObtenerPorFolioAsync(ingreso.Folio, Arg.Any<CancellationToken>()).Returns(ingreso);

        var resultado = await CrearHandlerSolicitud().Handle(Pedir(ingreso.Folio), CancellationToken.None);

        Assert.False(resultado.Exito);
        Assert.Equal("INGRESO_NO_ACTIVO", resultado.CodigoError);
    }

    [Fact]
    public async Task Solicitar_AlmacenNoResponde_QuedaPendienteConElMismoBorrador()
    {
        var borrador = Guid.NewGuid();
        _almacen.CrearSolicitudAsync(Arg.Any<SolicitudInsumosAlmacen>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new TimeoutException("sin respuesta"));

        var resultado = await CrearHandlerSolicitud().Handle(Pedir(borradorId: borrador), CancellationToken.None);

        Assert.True(resultado.Exito);
        Assert.True(resultado.Valor!.PendienteEnvio);
        Assert.Equal(borrador, resultado.Valor.BorradorId);
        Assert.Null(resultado.Valor.FolioAlmacen);
    }

    [Fact]
    public async Task Solicitar_ReintentoDeUnaYaEnviada_NoSeVuelveAMandar()
    {
        var existente = CrearRequisicion();
        _requisiciones.ObtenerPorIdAsync(existente.Id, Arg.Any<CancellationToken>()).Returns(existente);

        var resultado = await CrearHandlerSolicitud().Handle(Pedir(borradorId: existente.Id), CancellationToken.None);

        Assert.True(resultado.Exito);
        Assert.Equal("ALM-0001", resultado.Valor!.FolioAlmacen);
        await _almacen.DidNotReceiveWithAnyArgs().CrearSolicitudAsync(default!, default);
        await _requisiciones.DidNotReceiveWithAnyArgs().AgregarAsync(default!, default);
    }

    [Fact]
    public async Task Solicitar_AlmacenRechaza_SeMarcaRechazada()
    {
        _almacen.CrearSolicitudAsync(Arg.Any<SolicitudInsumosAlmacen>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new HttpRequestException("sin existencias", null, HttpStatusCode.UnprocessableEntity));

        var resultado = await CrearHandlerSolicitud().Handle(Pedir(), CancellationToken.None);

        Assert.False(resultado.Exito);
        Assert.Equal("ALMACEN_RECHAZO_SOLICITUD", resultado.CodigoError);
        await _requisiciones.Received(1).RegistrarResultadoEnvioAsync(
            Arg.Any<Guid>(), null, CodigosAlmacen.EstadoRechazada, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Seguimiento_SurtidaSinCantidades_SeTomaComoEntregadaCompleta()
    {
        var requisicion = CrearRequisicion();
        _requisiciones.ObtenerPorFolioAlmacenAsync("ALM-0001", Arg.Any<CancellationToken>()).Returns(requisicion);
        _almacen.ConsultarSeguimientoAsync("ALM-0001", Arg.Any<CancellationToken>()).Returns(
            new SeguimientoInsumosDto("ALM-0001", CodigosAlmacen.EstadoSurtida, null, ["SAL-0001"], null));

        var resultado = await new ActualizarSeguimientoInsumosHandler(_requisiciones, _almacen).Handle(
            new ActualizarSeguimientoInsumosCommand("ALM-0001"), CancellationToken.None);

        Assert.True(resultado.Exito);
        Assert.Equal(CodigosAlmacen.EstadoSurtida, resultado.Valor!.Estado);
        Assert.All(resultado.Valor.Partidas, p => Assert.Equal(p.Solicitada, p.Entregada));
        Assert.All(resultado.Valor.Partidas, p => Assert.Equal(0, p.Pendiente));
        Assert.Equal("SAL-0001", Assert.Single(resultado.Valor.Comprobantes));
    }

    [Fact]
    public void Mezclar_SurtidaParcial_UsaLasCantidadesDeAlmacen()
    {
        var seguimiento = new SeguimientoInsumosDto(
            "ALM-0001",
            CodigosAlmacen.EstadoSurtidaParcial,
            [new SeguimientoPartidaDto("INS-GASA-10", 10, 10, 6, 6, 0, 4)],
            ["SAL-0001"],
            null);

        var partidas = ActualizarSeguimientoInsumosHandler.Mezclar(CrearRequisicion().Partidas, seguimiento);

        Assert.Equal(6, partidas[0].Entregada);
        Assert.Equal(4, partidas[0].Pendiente);
        Assert.Equal(0, partidas[1].Entregada);
        Assert.Equal(3, partidas[1].Pendiente);
    }

    [Fact]
    public async Task Recepcion_FolioDeSalidaDesconocido_DevuelveComprobanteNoEncontrado()
    {
        var requisicion = CrearRequisicion(CodigosAlmacen.EstadoSurtida);
        _requisiciones.ObtenerPorFolioAlmacenAsync("ALM-0001", Arg.Any<CancellationToken>()).Returns(requisicion);

        var resultado = await new ConfirmarRecepcionInsumosHandler(_requisiciones, _almacen, _usuario).Handle(
            new ConfirmarRecepcionInsumosCommand("ALM-0001", "SAL-9999", [new PartidaAceptadaInsumo("INS-GASA-10", 10)]),
            CancellationToken.None);

        Assert.False(resultado.Exito);
        Assert.Equal("COMPROBANTE_NO_ENCONTRADO", resultado.CodigoError);
    }

    [Fact]
    public async Task Recepcion_AlmacenConfirma_GuardaPrimeroYMarcaElAcuse()
    {
        var requisicion = CrearRequisicion(CodigosAlmacen.EstadoSurtida);
        requisicion.Comprobantes.Add("SAL-0001");
        _requisiciones.ObtenerPorFolioAlmacenAsync("ALM-0001", Arg.Any<CancellationToken>()).Returns(requisicion);
        _requisiciones.AgregarRecepcionAsync(requisicion.Id, Arg.Any<RecepcionInsumos>(), Arg.Any<CancellationToken>()).Returns(true);
        _almacen.ConfirmarRecepcionAsync("ALM-0001", Arg.Any<AcuseRecepcionInsumos>(), Arg.Any<CancellationToken>())
            .Returns(CodigosAlmacen.EstadoRecibida);

        var resultado = await new ConfirmarRecepcionInsumosHandler(_requisiciones, _almacen, _usuario).Handle(
            new ConfirmarRecepcionInsumosCommand(
                "ALM-0001", "SAL-0001", [new PartidaAceptadaInsumo("INS-GASA-10", 9)], "Llegó un paquete abierto"),
            CancellationToken.None);

        Assert.True(resultado.Exito);
        Assert.False(resultado.Valor!.AcusePendiente);
        Assert.Equal(CodigosAlmacen.EstadoRecibida, resultado.Valor.Estado);

        Received.InOrder(() =>
        {
            _requisiciones.AgregarRecepcionAsync(
                requisicion.Id,
                Arg.Is<RecepcionInsumos>(r =>
                    r.FolioSalida == "SAL-0001" &&
                    r.RecibidoPor == "enf-01" &&
                    r.Partidas[0].CantidadAceptada == 9 &&
                    !r.AcuseEnviado),
                Arg.Any<CancellationToken>());
            _almacen.ConfirmarRecepcionAsync(
                "ALM-0001",
                Arg.Is<AcuseRecepcionInsumos>(a => a.Observaciones == "Llegó un paquete abierto"),
                Arg.Any<CancellationToken>());
            _requisiciones.MarcarAcuseRecepcionAsync(
                requisicion.Id, "SAL-0001", CodigosAlmacen.EstadoRecibida, Arg.Any<CancellationToken>());
        });
    }

    [Fact]
    public async Task Recepcion_CantidadMayorALaPedida_DevuelveCantidadInvalida()
    {
        var requisicion = CrearRequisicion(CodigosAlmacen.EstadoSurtida);
        requisicion.Comprobantes.Add("SAL-0001");
        _requisiciones.ObtenerPorFolioAlmacenAsync("ALM-0001", Arg.Any<CancellationToken>()).Returns(requisicion);

        var resultado = await new ConfirmarRecepcionInsumosHandler(_requisiciones, _almacen, _usuario).Handle(
            new ConfirmarRecepcionInsumosCommand("ALM-0001", "SAL-0001", [new PartidaAceptadaInsumo("INS-SUT-30", 5)]),
            CancellationToken.None);

        Assert.False(resultado.Exito);
        Assert.Equal("CANTIDAD_INVALIDA", resultado.CodigoError);
        await _requisiciones.DidNotReceiveWithAnyArgs().AgregarRecepcionAsync(Guid.Empty, default!, default);
    }

    [Fact]
    public void Validator_PartidasRepetidasOVacias_NoPasa()
    {
        var validator = new SolicitarInsumosValidator();

        Assert.False(validator.Validate(new SolicitarInsumosCommand(PrioridadInsumos.Normal, [])).IsValid);
        Assert.False(validator.Validate(new SolicitarInsumosCommand(
            PrioridadInsumos.Normal,
            [new PartidaSolicitudInsumo("INS-GASA-10", 1), new PartidaSolicitudInsumo("ins-gasa-10", 2)])).IsValid);
        Assert.False(validator.Validate(new SolicitarInsumosCommand(
            PrioridadInsumos.Normal, [new PartidaSolicitudInsumo("{\"$ne\":1}", 1)])).IsValid);
        Assert.False(validator.Validate(new SolicitarInsumosCommand(
            PrioridadInsumos.Normal, [new PartidaSolicitudInsumo("INS-GASA-10", 0)])).IsValid);
        Assert.True(validator.Validate(Pedir()).IsValid);
    }
}
