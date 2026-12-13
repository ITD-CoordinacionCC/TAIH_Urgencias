using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Urgencias.Application.CasosUso.SolicitudesExternas.ActualizarEstadoSolicitudes;
using Urgencias.Application.ModulosExternos;
using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Application.Repositorios;
using Urgencias.Domain.Comun;
using Urgencias.Domain.Entidades;
using Urgencias.Domain.Enums;
using Xunit;

namespace Urgencias.Tests.CasosUso;

/// <summary>
/// CU23: ramas que faltaban al actualizar el estado de las solicitudes externas de un folio
/// (módulo caído a la mitad, solicitudes sin folio, folios que el módulo no reconoce y datos parciales).
/// </summary>
public sealed class RamasEstadoSolicitudesTests
{
    private const string Folio = "URG-20261213-00000801";

    private readonly IIngresoUrgenciasRepositorio _ingresos = Substitute.For<IIngresoUrgenciasRepositorio>();
    private readonly IRegistroClinicoRepositorio _registroClinico = Substitute.For<IRegistroClinicoRepositorio>();
    private readonly IRequisicionInsumosRepositorio _requisiciones = Substitute.For<IRequisicionInsumosRepositorio>();
    private readonly IBancoDeSangreCliente _banco = Substitute.For<IBancoDeSangreCliente>();
    private readonly IImagenologiaCliente _imagenologia = Substitute.For<IImagenologiaCliente>();
    private readonly IAlmacenCliente _almacen = Substitute.For<IAlmacenCliente>();
    private readonly IFarmaciaCliente _farmacia = Substitute.For<IFarmaciaCliente>();

    private ActualizarEstadoSolicitudesHandler CrearHandler() =>
        new(_ingresos, _registroClinico, _requisiciones, _banco, _imagenologia, _almacen, _farmacia);

    private IngresoUrgencias CrearIngreso(params RequisicionInsumos[] requisiciones)
    {
        var ingreso = new IngresoUrgencias { Folio = Folio, PacienteUuid = Guid.NewGuid(), Estado = EstadoIngresoUrgencias.EnAtencion };
        _ingresos.ObtenerPorFolioAsync(Folio, Arg.Any<CancellationToken>()).Returns(ingreso);
        _requisiciones.ListarPorFolioIngresoAsync(Folio, Arg.Any<CancellationToken>()).Returns(requisiciones);
        return ingreso;
    }

    private static SolicitudSangreEstabilizacion Sangre(string? folioBanco, string estado = CodigosBancoSangre.EstadoEnAtencion) => new()
    {
        FolioBancoSangre = folioBanco, Componente = ComponenteSanguineo.Eritrocitos, Solicitadas = 2, EstadoBanco = estado
    };

    private static SolicitudEstudioImagenRegistro Estudio(string? folioImagen, string estado = CodigosImagenologia.EstadoSolicitada) => new()
    {
        FolioImagenologia = folioImagen, Estudio = "RADIOGRAFIA", Prioridad = "URGENTE", EstadoImagenologia = estado
    };

    private static RecetaUrgencias Receta(string? folioFarmacia, string estado = CodigosFarmacia.EstadoRecibida) => new()
    {
        FolioFarmacia = folioFarmacia, EstadoFarmacia = estado
    };

    private static RequisicionInsumos Requisicion(string? folioAlmacen, string estado = CodigosAlmacen.EstadoSolicitada) => new()
    {
        FolioAlmacen = folioAlmacen, FolioIngreso = Folio, EstadoAlmacen = estado
    };

    [Fact]
    public async Task ModuloQueNoResponde_NoSeLeVuelveAPreguntarEnElMismoFolio()
    {
        var ingreso = CrearIngreso(Requisicion("ALM-1"), Requisicion("ALM-2"));
        ingreso.SolicitudesSangre.AddRange([Sangre("BS-1"), Sangre("BS-2")]);
        ingreso.SolicitudesImagen.AddRange([Estudio("IMG-1"), Estudio("IMG-2")]);
        ingreso.Recetas.AddRange([Receta("FAR-1"), Receta("FAR-2")]);
        _banco.ConsultarSolicitudAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).ThrowsAsync(new TimeoutException("sin respuesta"));
        _imagenologia.ConsultarSolicitudAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).ThrowsAsync(new HttpRequestException("caído"));
        _almacen.ConsultarSeguimientoAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).ThrowsAsync(new TaskCanceledException("timeout"));
        _farmacia.ConsultarRecetaAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).ThrowsAsync(new TimeoutException("sin respuesta"));

        var resultado = await CrearHandler().Handle(new ActualizarEstadoSolicitudesCommand(Folio), CancellationToken.None);

        Assert.True(resultado.Exito);
        Assert.Equal(8, resultado.Valor?.Solicitudes.Count);
        await _banco.Received(1).ConsultarSolicitudAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
        await _imagenologia.Received(1).ConsultarSolicitudAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
        await _almacen.Received(1).ConsultarSeguimientoAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
        await _farmacia.Received(1).ConsultarRecetaAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SolicitudesSinFolio_NoSeConsultanYQuedanComoPendientes()
    {
        var ingreso = CrearIngreso(Requisicion(null, CodigosAlmacen.EstadoPendienteEnvio));
        ingreso.SolicitudesSangre.Add(Sangre(null, CodigosBancoSangre.EstadoPendienteEnvio));
        ingreso.SolicitudesImagen.Add(Estudio(null, CodigosImagenologia.EstadoPendienteEnvio));
        ingreso.Recetas.Add(Receta(null, CodigosFarmacia.EstadoPendienteEnvio));

        var resultado = await CrearHandler().Handle(new ActualizarEstadoSolicitudesCommand(Folio), CancellationToken.None);

        var valor = resultado.Valor;
        Assert.NotNull(valor);
        Assert.Equal(4, valor.Solicitudes.Count);
        Assert.All(valor.Solicitudes, s => Assert.True(s.PendienteEnvio));
        Assert.Contains(valor.Avisos, a => a.Contains("pendiente", StringComparison.OrdinalIgnoreCase));
        await _banco.DidNotReceiveWithAnyArgs().ConsultarSolicitudAsync(default!, default);
        await _imagenologia.DidNotReceiveWithAnyArgs().ConsultarSolicitudAsync(default!, default);
        await _almacen.DidNotReceiveWithAnyArgs().ConsultarSeguimientoAsync(default!, default);
        await _farmacia.DidNotReceiveWithAnyArgs().ConsultarRecetaAsync(default!, default);
    }

    [Fact]
    public async Task ModuloNoReconoceElFolio_AvisaPorCadaUno()
    {
        var ingreso = CrearIngreso(Requisicion("ALM-9"));
        ingreso.SolicitudesSangre.Add(Sangre("BS-9"));
        ingreso.SolicitudesImagen.Add(Estudio("IMG-9"));
        _banco.ConsultarSolicitudAsync("BS-9", Arg.Any<CancellationToken>()).Returns((EstadoSolicitudSangreDto?)null);
        _imagenologia.ConsultarSolicitudAsync("IMG-9", Arg.Any<CancellationToken>()).Returns((EstadoEstudioImagenDto?)null);
        _almacen.ConsultarSeguimientoAsync("ALM-9", Arg.Any<CancellationToken>()).Returns((SeguimientoInsumosDto?)null);

        var resultado = await CrearHandler().Handle(new ActualizarEstadoSolicitudesCommand(Folio), CancellationToken.None);

        var avisos = resultado.Valor?.Avisos ?? [];
        Assert.Contains(avisos, a => a.Contains("BS-9", StringComparison.Ordinal));
        Assert.Contains(avisos, a => a.Contains("IMG-9", StringComparison.Ordinal));
        Assert.Contains(avisos, a => a.Contains("ALM-9", StringComparison.Ordinal));
        Assert.All(resultado.Valor?.Solicitudes ?? [], s => Assert.False(s.Actualizada));
    }

    [Fact]
    public async Task Imagen_ElResultadoEsLaImpresionOElMotivoDeCancelacion()
    {
        var ingreso = CrearIngreso();
        var informado = Estudio("IMG-A");
        var cancelado = Estudio("IMG-B");
        ingreso.SolicitudesImagen.AddRange([informado, cancelado]);
        _imagenologia.ConsultarSolicitudAsync("IMG-A", Arg.Any<CancellationToken>()).Returns(new EstadoEstudioImagenDto(
            "IMG-A", "RADIOGRAFIA", CodigosImagenologia.EstadoInformada, null, null, null,
            new InformeRadiologicoDto(null, "Sin fracturas", null, null, true)));
        _imagenologia.ConsultarSolicitudAsync("IMG-B", Arg.Any<CancellationToken>()).Returns(new EstadoEstudioImagenDto(
            "IMG-B", "RADIOGRAFIA", CodigosImagenologia.EstadoCancelada, null, "Paciente no acudió", null, null));

        var resultado = await CrearHandler().Handle(new ActualizarEstadoSolicitudesCommand(Folio), CancellationToken.None);

        Assert.True(resultado.Exito);
        await _registroClinico.Received(1).ActualizarEstadoSolicitudImagenAsync(
            ingreso.Id, informado.Id, "IMG-A", CodigosImagenologia.EstadoInformada, "Sin fracturas",
            Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>());
        await _registroClinico.Received(1).ActualizarEstadoSolicitudImagenAsync(
            ingreso.Id, cancelado.Id, "IMG-B", CodigosImagenologia.EstadoCancelada, "Paciente no acudió",
            Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Farmacia_SinPartidasEnLaRespuesta_ConservaLoQueYaSeHabiaSurtido()
    {
        var ingreso = CrearIngreso();
        var receta = Receta("FAR-1");
        receta.Surtido = [new PartidaSurtida { ClaveCuadroBasico = "SIM-MED-001", Solicitada = 9, Surtida = 6 }];
        ingreso.Recetas.Add(receta);
        _farmacia.ConsultarRecetaAsync("FAR-1", Arg.Any<CancellationToken>())
            .Returns(new AcuseRecetaFarmacia("FAR-1", CodigosFarmacia.EstadoEntregada, [], null));

        var resultado = await CrearHandler().Handle(new ActualizarEstadoSolicitudesCommand(Folio), CancellationToken.None);

        Assert.True(resultado.Exito);
        await _registroClinico.Received(1).ActualizarEstadoRecetaAsync(
            ingreso.Id, receta.Id, "FAR-1", CodigosFarmacia.EstadoEntregada, Arg.Any<string?>(),
            Arg.Is<IReadOnlyList<PartidaSurtida>>(l => l.Count == 1 && l[0].Surtida == 6),
            Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>());
    }
}
