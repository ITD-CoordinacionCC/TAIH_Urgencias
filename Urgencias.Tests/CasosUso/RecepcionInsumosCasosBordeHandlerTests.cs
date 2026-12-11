using System.Net;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Urgencias.Application.CasosUso.Insumos.ConfirmarRecepcionInsumos;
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
/// CU21: casos borde al confirmar la recepción de insumos y mandar el acuse a Almacén.
/// </summary>
public sealed class RecepcionInsumosCasosBordeHandlerTests
{
    private const string FolioAlmacen = "ALM-0401";
    private const string FolioSalida = "SAL-0401";
    private const string Gasa = "INS-GASA-10";

    private readonly IRequisicionInsumosRepositorio _requisiciones = Substitute.For<IRequisicionInsumosRepositorio>();
    private readonly IAlmacenCliente _almacen = Substitute.For<IAlmacenCliente>();
    private readonly IUsuarioActual _usuario = Substitute.For<IUsuarioActual>();

    public RecepcionInsumosCasosBordeHandlerTests()
    {
        _usuario.UsuarioId.Returns("enf-01");
        _usuario.Rol.Returns(RolesUrgencias.Enfermeria);
    }

    private ConfirmarRecepcionInsumosHandler CrearHandler() => new(_requisiciones, _almacen, _usuario);

    private static ConfirmarRecepcionInsumosCommand Recibir(int cantidad = 10, string clave = Gasa, string? observaciones = null) =>
        new(FolioAlmacen, FolioSalida, [new PartidaAceptadaInsumo(clave, cantidad)], observaciones);

    private RequisicionInsumos CrearRequisicion(RecepcionInsumos? recepcionPrevia = null)
    {
        var requisicion = new RequisicionInsumos
        {
            FolioAlmacen = FolioAlmacen,
            Prioridad = PrioridadInsumos.Urgente,
            EstadoAlmacen = CodigosAlmacen.EstadoSurtida,
            Partidas = [new PartidaRequisicion { Clave = Gasa, Nombre = "Gasa", Unidad = "paquete", Solicitada = 10 }],
            Comprobantes = [FolioSalida]
        };

        if (recepcionPrevia is not null)
        {
            requisicion.Recepciones.Add(recepcionPrevia);
        }

        _requisiciones.ObtenerPorFolioAlmacenAsync(FolioAlmacen, Arg.Any<CancellationToken>()).Returns(requisicion);
        _requisiciones.AgregarRecepcionAsync(requisicion.Id, Arg.Any<RecepcionInsumos>(), Arg.Any<CancellationToken>()).Returns(true);
        return requisicion;
    }

    private static RecepcionInsumos RecepcionGuardada(bool acuseEnviado) => new()
    {
        FolioSalida = FolioSalida,
        RecibidoPor = "enf-02",
        Rol = RolesUrgencias.Enfermeria,
        Partidas = [new PartidaRecibida { Clave = Gasa, CantidadAceptada = 8 }],
        AcuseEnviado = acuseEnviado
    };

    [Fact]
    public async Task Recepcion_RequisicionInexistente_DevuelveNoEncontrada()
    {
        _requisiciones.ObtenerPorFolioAlmacenAsync(FolioAlmacen, Arg.Any<CancellationToken>()).Returns((RequisicionInsumos?)null);

        var resultado = await CrearHandler().Handle(Recibir(), CancellationToken.None);

        Assert.Equal("REQUISICION_NO_ENCONTRADA", resultado.CodigoError);
    }

    [Fact]
    public async Task Recepcion_SalidaYaConAcuse_NoSeRegistraDosVeces()
    {
        CrearRequisicion(RecepcionGuardada(acuseEnviado: true));

        var resultado = await CrearHandler().Handle(Recibir(), CancellationToken.None);

        Assert.Equal("RECEPCION_YA_REGISTRADA", resultado.CodigoError);
        await _almacen.DidNotReceiveWithAnyArgs().ConfirmarRecepcionAsync(default!, default!, default);
    }

    [Fact]
    public async Task Recepcion_ClaveQueNoSePidio_DevuelveInsumoNoEncontrado()
    {
        CrearRequisicion();

        var resultado = await CrearHandler().Handle(Recibir(clave: "INS-SUT-30"), CancellationToken.None);

        Assert.Equal("INSUMO_NO_ENCONTRADO", resultado.CodigoError);
        await _requisiciones.DidNotReceiveWithAnyArgs().AgregarRecepcionAsync(Guid.Empty, default!, default);
    }

    [Fact]
    public async Task Recepcion_OtraPersonaLaGuardoAlMismoTiempo_NoMandaAcuse()
    {
        var requisicion = CrearRequisicion();
        _requisiciones.AgregarRecepcionAsync(requisicion.Id, Arg.Any<RecepcionInsumos>(), Arg.Any<CancellationToken>()).Returns(false);

        var resultado = await CrearHandler().Handle(Recibir(), CancellationToken.None);

        Assert.Equal("RECEPCION_YA_REGISTRADA", resultado.CodigoError);
        await _almacen.DidNotReceiveWithAnyArgs().ConfirmarRecepcionAsync(default!, default!, default);
    }

    [Fact]
    public async Task Recepcion_ReintentoSinAcuse_ReenviaLaRecepcionGuardadaSinDuplicarla()
    {
        var requisicion = CrearRequisicion(RecepcionGuardada(acuseEnviado: false));
        _almacen.ConfirmarRecepcionAsync(FolioAlmacen, Arg.Any<AcuseRecepcionInsumos>(), Arg.Any<CancellationToken>())
            .Returns(CodigosAlmacen.EstadoRecibida);

        var resultado = await CrearHandler().Handle(Recibir(cantidad: 10), CancellationToken.None);

        Assert.True(resultado.Exito);
        var valor = resultado.Valor;
        Assert.NotNull(valor);
        Assert.False(valor.AcusePendiente);
        await _requisiciones.DidNotReceiveWithAnyArgs().AgregarRecepcionAsync(Guid.Empty, default!, default);
        await _almacen.Received(1).ConfirmarRecepcionAsync(
            FolioAlmacen,
            Arg.Is<AcuseRecepcionInsumos>(a => a.RecibidoPor == "enf-02" && a.PartidasAceptadas[0].CantidadAceptada == 8),
            Arg.Any<CancellationToken>());
        await _requisiciones.Received(1).MarcarAcuseRecepcionAsync(
            requisicion.Id, FolioSalida, CodigosAlmacen.EstadoRecibida, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Recepcion_ObservacionesEnBlancoYSinRol_SeMandanVacias()
    {
        _usuario.Rol.Returns((string?)null);
        CrearRequisicion();
        _almacen.ConfirmarRecepcionAsync(FolioAlmacen, Arg.Any<AcuseRecepcionInsumos>(), Arg.Any<CancellationToken>())
            .Returns(CodigosAlmacen.EstadoRecibida);

        var resultado = await CrearHandler().Handle(Recibir(observaciones: "   "), CancellationToken.None);

        Assert.True(resultado.Exito);
        await _almacen.Received(1).ConfirmarRecepcionAsync(
            FolioAlmacen,
            Arg.Is<AcuseRecepcionInsumos>(a => a.Observaciones == null && a.Rol == string.Empty),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Recepcion_AlmacenRechazaElAcuse_QuedaGuardadaPeroAvisa()
    {
        var requisicion = CrearRequisicion();
        _almacen.ConfirmarRecepcionAsync(FolioAlmacen, Arg.Any<AcuseRecepcionInsumos>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new HttpRequestException("Folio de salida no encontrado", null, HttpStatusCode.NotFound));

        var resultado = await CrearHandler().Handle(Recibir(), CancellationToken.None);

        Assert.Equal("ALMACEN_RECHAZO_ACUSE", resultado.CodigoError);
        await _requisiciones.Received(1).AgregarRecepcionAsync(requisicion.Id, Arg.Any<RecepcionInsumos>(), Arg.Any<CancellationToken>());
        await _requisiciones.DidNotReceiveWithAnyArgs().MarcarAcuseRecepcionAsync(Guid.Empty, default!, default!, default);
    }

    [Fact]
    public async Task Recepcion_AlmacenNoResponde_QuedaConAcusePendiente()
    {
        CrearRequisicion();
        _almacen.ConfirmarRecepcionAsync(FolioAlmacen, Arg.Any<AcuseRecepcionInsumos>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new TaskCanceledException("timeout"));

        var resultado = await CrearHandler().Handle(Recibir(), CancellationToken.None);

        Assert.True(resultado.Exito);
        var valor = resultado.Valor;
        Assert.NotNull(valor);
        Assert.True(valor.AcusePendiente);
        Assert.Equal(CodigosAlmacen.EstadoSurtida, valor.Estado);
        await _requisiciones.DidNotReceiveWithAnyArgs().MarcarAcuseRecepcionAsync(Guid.Empty, default!, default!, default);
    }
}
