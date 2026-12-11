using System.Net;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Urgencias.Application.CasosUso.Sangre.ActualizarSolicitudSangre;
using Urgencias.Application.CasosUso.Sangre.SolicitarAdicionalesSangre;
using Urgencias.Application.ModulosExternos;
using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Application.Repositorios;
using Urgencias.Domain.Comun;
using Urgencias.Domain.Entidades;
using Urgencias.Domain.Enums;
using Xunit;

namespace Urgencias.Tests.CasosUso;

/// <summary>
/// CU15: casos borde de unidades adicionales y de la actualización del estado con Banco de Sangre.
/// </summary>
public sealed class SangreCasosBordeHandlerTests
{
    private const string Folio = "URG-20261211-00000301";
    private const string FolioBanco = "BS-0301";

    private readonly IIngresoUrgenciasRepositorio _ingresos = Substitute.For<IIngresoUrgenciasRepositorio>();
    private readonly IRegistroClinicoRepositorio _registroClinico = Substitute.For<IRegistroClinicoRepositorio>();
    private readonly IBancoDeSangreCliente _banco = Substitute.For<IBancoDeSangreCliente>();

    private SolicitarAdicionalesSangreHandler HandlerAdicionales() => new(_ingresos, _registroClinico, _banco);

    private ActualizarSolicitudSangreHandler HandlerActualizar() => new(_ingresos, _registroClinico, _banco);

    private (IngresoUrgencias Ingreso, SolicitudSangreEstabilizacion Solicitud) CrearIngresoConSolicitud(
        EstadoIngresoUrgencias estado = EstadoIngresoUrgencias.EnAtencion,
        string estadoBanco = CodigosBancoSangre.EstadoEnAtencion)
    {
        var uidTriage = Guid.NewGuid();
        var ingreso = new IngresoUrgencias
        {
            Folio = Folio,
            PacienteUuid = Guid.NewGuid(),
            UidTriageActual = uidTriage,
            Estado = estado
        };
        var solicitud = new SolicitudSangreEstabilizacion
        {
            FolioBancoSangre = FolioBanco,
            Componente = ComponenteSanguineo.Eritrocitos,
            Prioridad = PrioridadSangre.Urgente,
            UidTriage = uidTriage,
            Solicitadas = 2,
            Entregadas = 1,
            EstadoBanco = estadoBanco
        };
        ingreso.SolicitudesSangre.Add(solicitud);
        _ingresos.ObtenerPorFolioAsync(Folio, Arg.Any<CancellationToken>()).Returns(ingreso);
        return (ingreso, solicitud);
    }

    // ---------- Unidades adicionales ----------

    [Fact]
    public async Task Adicionales_FolioInexistente_DevuelveFolioNoEncontrado()
    {
        _ingresos.ObtenerPorFolioAsync(Folio, Arg.Any<CancellationToken>()).Returns((IngresoUrgencias?)null);

        var resultado = await HandlerAdicionales().Handle(
            new SolicitarAdicionalesSangreCommand(Folio, FolioBanco, 1), CancellationToken.None);

        Assert.Equal("FOLIO_NO_ENCONTRADO", resultado.CodigoError);
    }

    [Fact]
    public async Task Adicionales_IngresoEgresado_DevuelveIngresoNoActivo()
    {
        CrearIngresoConSolicitud(EstadoIngresoUrgencias.Egresado);

        var resultado = await HandlerAdicionales().Handle(
            new SolicitarAdicionalesSangreCommand(Folio, FolioBanco, 1), CancellationToken.None);

        Assert.Equal("INGRESO_NO_ACTIVO", resultado.CodigoError);
        await _banco.DidNotReceiveWithAnyArgs().SolicitarAdicionalesAsync(default!, default!, default);
    }

    [Fact]
    public async Task Adicionales_FolioDeBancoAjeno_DevuelveSolicitudNoEncontrada()
    {
        CrearIngresoConSolicitud();

        var resultado = await HandlerAdicionales().Handle(
            new SolicitarAdicionalesSangreCommand(Folio, "BS-9999", 1), CancellationToken.None);

        Assert.Equal("SOLICITUD_SANGRE_NO_ENCONTRADA", resultado.CodigoError);
    }

    [Theory]
    [InlineData(CodigosBancoSangre.EstadoRechazada)]
    [InlineData(CodigosBancoSangre.EstadoCancelada)]
    public async Task Adicionales_SolicitudCerrada_PideHacerUnaNueva(string estadoBanco)
    {
        CrearIngresoConSolicitud(estadoBanco: estadoBanco);

        var resultado = await HandlerAdicionales().Handle(
            new SolicitarAdicionalesSangreCommand(Folio, FolioBanco, 1), CancellationToken.None);

        Assert.Equal("SOLICITUD_SANGRE_CERRADA", resultado.CodigoError);
        await _banco.DidNotReceiveWithAnyArgs().SolicitarAdicionalesAsync(default!, default!, default);
    }

    [Fact]
    public async Task Adicionales_BancoRechazaDatos_NoSeRegistraNiSeSuma()
    {
        var (_, solicitud) = CrearIngresoConSolicitud();
        _banco.SolicitarAdicionalesAsync(FolioBanco, Arg.Any<AdicionalSangre>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new HttpRequestException("sin existencias", null, HttpStatusCode.UnprocessableEntity));

        var resultado = await HandlerAdicionales().Handle(
            new SolicitarAdicionalesSangreCommand(Folio, FolioBanco, 2), CancellationToken.None);

        Assert.Equal("BANCO_RECHAZO_ADICIONALES", resultado.CodigoError);
        Assert.Equal(2, solicitud.Solicitadas);
        await _registroClinico.DidNotReceiveWithAnyArgs()
            .RegistrarAdicionalSangreAsync(Guid.Empty, Guid.Empty, Guid.Empty, default, default!, default);
    }

    [Fact]
    public async Task Adicionales_BancoNoResponde_IndicaElUidParaReintentar()
    {
        var (_, solicitud) = CrearIngresoConSolicitud();
        var uid = Guid.NewGuid();
        _banco.SolicitarAdicionalesAsync(FolioBanco, Arg.Any<AdicionalSangre>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new TimeoutException("sin respuesta"));

        var resultado = await HandlerAdicionales().Handle(
            new SolicitarAdicionalesSangreCommand(Folio, FolioBanco, 2, uid), CancellationToken.None);

        Assert.Equal("BANCO_NO_DISPONIBLE", resultado.CodigoError);
        Assert.Contains(uid.ToString(), resultado.MensajeError);
        Assert.Equal(2, solicitud.Solicitadas);
        Assert.DoesNotContain(uid, solicitud.UidsAdicionales);
    }

    // ---------- Actualizar estado con Banco ----------

    [Fact]
    public async Task Actualizar_FolioInexistente_DevuelveFolioNoEncontrado()
    {
        _ingresos.ObtenerPorFolioAsync(Folio, Arg.Any<CancellationToken>()).Returns((IngresoUrgencias?)null);

        var resultado = await HandlerActualizar().Handle(
            new ActualizarSolicitudSangreCommand(Folio, FolioBanco), CancellationToken.None);

        Assert.Equal("FOLIO_NO_ENCONTRADO", resultado.CodigoError);
    }

    [Fact]
    public async Task Actualizar_FolioDeBancoAjeno_NoConsultaABanco()
    {
        CrearIngresoConSolicitud();

        var resultado = await HandlerActualizar().Handle(
            new ActualizarSolicitudSangreCommand(Folio, "BS-9999"), CancellationToken.None);

        Assert.Equal("SOLICITUD_SANGRE_NO_ENCONTRADA", resultado.CodigoError);
        await _banco.DidNotReceiveWithAnyArgs().ConsultarSolicitudAsync(default!, default);
    }

    [Fact]
    public async Task Actualizar_BancoNoReconoceElFolio_NoActualizaNada()
    {
        CrearIngresoConSolicitud();
        _banco.ConsultarSolicitudAsync(FolioBanco, Arg.Any<CancellationToken>()).Returns((EstadoSolicitudSangreDto?)null);

        var resultado = await HandlerActualizar().Handle(
            new ActualizarSolicitudSangreCommand(Folio, FolioBanco), CancellationToken.None);

        Assert.Equal("SOLICITUD_SANGRE_NO_ENCONTRADA", resultado.CodigoError);
        await _registroClinico.DidNotReceiveWithAnyArgs()
            .ActualizarEstadoSolicitudSangreAsync(Guid.Empty, Guid.Empty, default!, default, default, default);
    }

    [Fact]
    public async Task Actualizar_BancoRechazaConMotivo_ConservaEntregadasYMuestraElMotivo()
    {
        var (ingreso, solicitud) = CrearIngresoConSolicitud();
        _banco.ConsultarSolicitudAsync(FolioBanco, Arg.Any<CancellationToken>())
            .Returns(new EstadoSolicitudSangreDto(FolioBanco, CodigosBancoSangre.EstadoRechazada, null, "Muestra hemolizada", null));

        var resultado = await HandlerActualizar().Handle(
            new ActualizarSolicitudSangreCommand(Folio, FolioBanco), CancellationToken.None);

        Assert.True(resultado.Exito);
        var valor = resultado.Valor;
        Assert.NotNull(valor);
        Assert.Equal(CodigosBancoSangre.EstadoRechazada, valor.Estado);
        Assert.Equal(1, valor.Entregadas);
        Assert.Equal("Muestra hemolizada", Assert.Single(valor.Avisos));
        await _registroClinico.Received(1).ActualizarEstadoSolicitudSangreAsync(
            ingreso.Id, solicitud.Id, CodigosBancoSangre.EstadoRechazada, 1, Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Actualizar_BancoNoResponde_ConservaElUltimoEstado()
    {
        var (_, solicitud) = CrearIngresoConSolicitud();
        _banco.ConsultarSolicitudAsync(FolioBanco, Arg.Any<CancellationToken>())
            .ThrowsAsync(new HttpRequestException("Banco caído"));

        var resultado = await HandlerActualizar().Handle(
            new ActualizarSolicitudSangreCommand(Folio, FolioBanco), CancellationToken.None);

        Assert.Equal("BANCO_NO_DISPONIBLE", resultado.CodigoError);
        Assert.Equal(CodigosBancoSangre.EstadoEnAtencion, solicitud.EstadoBanco);
        Assert.Equal(1, solicitud.Entregadas);
    }

    [Fact]
    public void CalcularEntregadas_NuncaDevuelveNegativos()
    {
        var solicitud = new SolicitudSangreEstabilizacion { Solicitadas = 2, Entregadas = 0 };
        var estado = new EstadoSolicitudSangreDto(FolioBanco, CodigosBancoSangre.EstadoEnAtencion, -3, null, null);

        Assert.Equal(0, ActualizarSolicitudSangreHandler.CalcularEntregadas(solicitud, estado));
    }
}
