using System.Net;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Urgencias.Application.CasosUso.Sangre.ActualizarSolicitudSangre;
using Urgencias.Application.CasosUso.Sangre.SolicitarAdicionalesSangre;
using Urgencias.Application.CasosUso.Sangre.SolicitarSangreEstabilizacion;
using Urgencias.Application.Comun.Seguridad;
using Urgencias.Application.ModulosExternos;
using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Application.Repositorios;
using Urgencias.Domain.Comun;
using Urgencias.Domain.Entidades;
using Urgencias.Domain.Enums;
using Xunit;

namespace Urgencias.Tests.CasosUso;

/// <summary>Pruebas de CU15: sangre de estabilización con Banco de Sangre v0.3.0.</summary>
public sealed class SangreEstabilizacionHandlerTests
{
    private readonly IIngresoUrgenciasRepositorio _ingresos = Substitute.For<IIngresoUrgenciasRepositorio>();
    private readonly IRegistroClinicoRepositorio _registroClinico = Substitute.For<IRegistroClinicoRepositorio>();
    private readonly IBancoDeSangreCliente _banco = Substitute.For<IBancoDeSangreCliente>();
    private readonly IUsuarioActual _usuario = Substitute.For<IUsuarioActual>();

    public SangreEstabilizacionHandlerTests()
    {
        _usuario.UsuarioId.Returns("med-01");
        _usuario.PersonalUuid.Returns((Guid?)Guid.NewGuid());
    }

    private SolicitarSangreEstabilizacionHandler CrearHandlerSolicitud() => new(_ingresos, _registroClinico, _banco, _usuario);

    private IngresoUrgencias CrearIngreso(bool conTriage = true)
    {
        var ingreso = new IngresoUrgencias
        {
            Folio = "URG-20261210-00000006",
            PacienteUuid = Guid.NewGuid(),
            UidTriageActual = conTriage ? Guid.NewGuid() : null,
            Estado = EstadoIngresoUrgencias.EnAtencion
        };

        _ingresos.ObtenerPorFolioAsync(ingreso.Folio, Arg.Any<CancellationToken>()).Returns(ingreso);
        _registroClinico.AgregarSolicitudSangreAsync(ingreso.Id, Arg.Any<SolicitudSangreEstabilizacion>(), Arg.Any<CancellationToken>())
            .Returns(true);
        return ingreso;
    }

    private static SolicitarSangreEstabilizacionCommand Pedir(string folio, int cantidad = 2) =>
        new(folio, ComponenteSanguineo.Eritrocitos, cantidad, PrioridadSangre.Urgente);

    [Fact]
    public async Task Solicitar_BancoRecibe_GuardaAntesDeEnviarYLuegoElFolio()
    {
        var ingreso = CrearIngreso();
        _banco.CrearSolicitudAsync(Arg.Any<SolicitudSangre>(), Arg.Any<CancellationToken>())
            .Returns(new AcuseSolicitudSangre("BS-0001", CodigosBancoSangre.EstadoRecibida));

        var resultado = await CrearHandlerSolicitud().Handle(Pedir(ingreso.Folio), CancellationToken.None);

        Assert.True(resultado.Exito);
        Assert.False(resultado.Valor!.PendienteEnvio);
        Assert.Equal("BS-0001", resultado.Valor.FolioBancoSangre);
        Assert.Equal("ERITROCITOS", resultado.Valor.Componente);
        Assert.Equal(2, resultado.Valor.Pendientes);

        Received.InOrder(() =>
        {
            _registroClinico.AgregarSolicitudSangreAsync(ingreso.Id, Arg.Any<SolicitudSangreEstabilizacion>(), Arg.Any<CancellationToken>());
            _banco.CrearSolicitudAsync(
                Arg.Is<SolicitudSangre>(s => s.UidTriage == ingreso.UidTriageActual && s.Cantidad == 2),
                Arg.Any<CancellationToken>());
            _registroClinico.ConfirmarEnvioSolicitudSangreAsync(
                ingreso.Id, Arg.Any<Guid>(), "BS-0001", CodigosBancoSangre.EstadoRecibida, Arg.Any<CancellationToken>());
        });
    }

    [Fact]
    public async Task Solicitar_SinTriage_DevuelveTriagePendiente()
    {
        var ingreso = CrearIngreso(conTriage: false);

        var resultado = await CrearHandlerSolicitud().Handle(Pedir(ingreso.Folio), CancellationToken.None);

        Assert.False(resultado.Exito);
        Assert.Equal("TRIAGE_PENDIENTE", resultado.CodigoError);
        await _banco.DidNotReceiveWithAnyArgs().CrearSolicitudAsync(default!, default);
    }

    [Fact]
    public async Task Solicitar_BancoNoResponde_QuedaPendienteSinConfirmar()
    {
        var ingreso = CrearIngreso();
        _banco.CrearSolicitudAsync(Arg.Any<SolicitudSangre>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new TaskCanceledException("timeout"));

        var resultado = await CrearHandlerSolicitud().Handle(Pedir(ingreso.Folio), CancellationToken.None);

        Assert.True(resultado.Exito);
        Assert.True(resultado.Valor!.PendienteEnvio);
        Assert.Equal(CodigosBancoSangre.EstadoPendienteEnvio, resultado.Valor.Estado);
        await _registroClinico.DidNotReceiveWithAnyArgs()
            .ConfirmarEnvioSolicitudSangreAsync(Guid.Empty, Guid.Empty, default!, default!, default);
    }

    [Fact]
    public async Task Solicitar_ReintentoDePendiente_ReutilizaElMismoUid()
    {
        var ingreso = CrearIngreso();
        var pendiente = new SolicitudSangreEstabilizacion
        {
            Componente = ComponenteSanguineo.Eritrocitos,
            Prioridad = PrioridadSangre.Urgente,
            UidTriage = ingreso.UidTriageActual!.Value,
            Solicitadas = 2,
            EstadoBanco = CodigosBancoSangre.EstadoPendienteEnvio
        };
        ingreso.SolicitudesSangre.Add(pendiente);
        _banco.CrearSolicitudAsync(Arg.Any<SolicitudSangre>(), Arg.Any<CancellationToken>())
            .Returns(new AcuseSolicitudSangre("BS-0002", CodigosBancoSangre.EstadoRecibida));

        var resultado = await CrearHandlerSolicitud().Handle(Pedir(ingreso.Folio), CancellationToken.None);

        Assert.True(resultado.Exito);
        Assert.Equal(pendiente.Id, resultado.Valor!.UidSolicitudOrigen);
        await _banco.Received(1).CrearSolicitudAsync(
            Arg.Is<SolicitudSangre>(s => s.UidSolicitudOrigen == pendiente.Id),
            Arg.Any<CancellationToken>());
        await _registroClinico.DidNotReceiveWithAnyArgs().AgregarSolicitudSangreAsync(Guid.Empty, default!, default);
    }

    [Fact]
    public async Task Solicitar_ComponenteYaPedido_DevuelveSolicitudExistente()
    {
        var ingreso = CrearIngreso();
        ingreso.SolicitudesSangre.Add(new SolicitudSangreEstabilizacion
        {
            FolioBancoSangre = "BS-0003",
            Componente = ComponenteSanguineo.Eritrocitos,
            Solicitadas = 2,
            EstadoBanco = CodigosBancoSangre.EstadoEnAtencion
        });

        var resultado = await CrearHandlerSolicitud().Handle(Pedir(ingreso.Folio), CancellationToken.None);

        Assert.False(resultado.Exito);
        Assert.Equal("SOLICITUD_SANGRE_EXISTENTE", resultado.CodigoError);
    }

    [Fact]
    public async Task Solicitar_BancoRechazaDatos_MarcaRechazadaYDevuelveError()
    {
        var ingreso = CrearIngreso();
        _banco.CrearSolicitudAsync(Arg.Any<SolicitudSangre>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new HttpRequestException("sin existencias", null, HttpStatusCode.UnprocessableEntity));

        var resultado = await CrearHandlerSolicitud().Handle(Pedir(ingreso.Folio), CancellationToken.None);

        Assert.False(resultado.Exito);
        Assert.Equal("BANCO_RECHAZO_SOLICITUD", resultado.CodigoError);
        await _registroClinico.Received(1).ActualizarEstadoSolicitudSangreAsync(
            ingreso.Id, Arg.Any<Guid>(), CodigosBancoSangre.EstadoRechazada, 0, Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Adicionales_BancoAcepta_SumaUnidadesConUidNuevo()
    {
        var ingreso = CrearIngreso();
        var solicitud = new SolicitudSangreEstabilizacion
        {
            FolioBancoSangre = "BS-0004",
            Componente = ComponenteSanguineo.Plaquetas,
            Solicitadas = 2,
            EstadoBanco = CodigosBancoSangre.EstadoEnAtencion
        };
        ingreso.SolicitudesSangre.Add(solicitud);
        _banco.SolicitarAdicionalesAsync("BS-0004", Arg.Any<AdicionalSangre>(), Arg.Any<CancellationToken>())
            .Returns(new AcuseSolicitudSangre("BS-0004", CodigosBancoSangre.EstadoEnAtencion));

        var resultado = await new SolicitarAdicionalesSangreHandler(_ingresos, _registroClinico, _banco).Handle(
            new SolicitarAdicionalesSangreCommand(ingreso.Folio, "BS-0004", 1),
            CancellationToken.None);

        Assert.True(resultado.Exito);
        Assert.Equal(3, resultado.Valor!.Solicitadas);
        await _registroClinico.Received(1).RegistrarAdicionalSangreAsync(
            ingreso.Id, solicitud.Id, Arg.Is<Guid>(g => g != Guid.Empty), 1, CodigosBancoSangre.EstadoEnAtencion, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Adicionales_UidYaConfirmado_NoSeMandaOtraVez()
    {
        var ingreso = CrearIngreso();
        var uidConfirmado = Guid.NewGuid();
        var solicitud = new SolicitudSangreEstabilizacion
        {
            FolioBancoSangre = "BS-0005",
            Componente = ComponenteSanguineo.Plaquetas,
            Solicitadas = 3,
            EstadoBanco = CodigosBancoSangre.EstadoEnAtencion
        };
        solicitud.UidsAdicionales.Add(uidConfirmado);
        ingreso.SolicitudesSangre.Add(solicitud);

        var resultado = await new SolicitarAdicionalesSangreHandler(_ingresos, _registroClinico, _banco).Handle(
            new SolicitarAdicionalesSangreCommand(ingreso.Folio, "BS-0005", 1, uidConfirmado),
            CancellationToken.None);

        Assert.True(resultado.Exito);
        Assert.Equal(3, resultado.Valor!.Solicitadas);
        await _banco.DidNotReceiveWithAnyArgs().SolicitarAdicionalesAsync(default!, default!, default);
    }

    [Fact]
    public async Task Actualizar_BancoEntregoSinInformarUnidades_SeTomanComoEntregadasTodas()
    {
        var ingreso = CrearIngreso();
        var solicitud = new SolicitudSangreEstabilizacion
        {
            FolioBancoSangre = "BS-0006",
            Componente = ComponenteSanguineo.Eritrocitos,
            Solicitadas = 2,
            EstadoBanco = CodigosBancoSangre.EstadoEnAtencion
        };
        ingreso.SolicitudesSangre.Add(solicitud);
        _banco.ConsultarSolicitudAsync("BS-0006", Arg.Any<CancellationToken>())
            .Returns(new EstadoSolicitudSangreDto("BS-0006", CodigosBancoSangre.EstadoEntregada, null, null, null));

        var resultado = await new ActualizarSolicitudSangreHandler(_ingresos, _registroClinico, _banco).Handle(
            new ActualizarSolicitudSangreCommand(ingreso.Folio, "BS-0006"),
            CancellationToken.None);

        Assert.True(resultado.Exito);
        Assert.Equal(2, resultado.Valor!.Entregadas);
        Assert.Equal(0, resultado.Valor.Pendientes);
        await _registroClinico.Received(1).ActualizarEstadoSolicitudSangreAsync(
            ingreso.Id, solicitud.Id, CodigosBancoSangre.EstadoEntregada, 2, Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public void Pendientes_SolicitudRechazada_NoQuedaNadaPendiente()
    {
        var solicitud = new SolicitudSangreEstabilizacion
        {
            Solicitadas = 4,
            Entregadas = 1,
            EstadoBanco = CodigosBancoSangre.EstadoEnAtencion
        };

        Assert.Equal(3, solicitud.Pendientes);

        solicitud.EstadoBanco = CodigosBancoSangre.EstadoRechazada;

        Assert.Equal(0, solicitud.Pendientes);
    }
}
