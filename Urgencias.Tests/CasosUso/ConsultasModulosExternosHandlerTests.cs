using System.Net;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Urgencias.Application.CasosUso.Imagenologia.ConsultarCatalogoEstudios;
using Urgencias.Application.CasosUso.Imagenologia.ConsultarEstudioImagen;
using Urgencias.Application.CasosUso.Insumos.ConsultarCatalogoInsumos;
using Urgencias.Application.CasosUso.Sangre.ConsultarDisponibilidadSangre;
using Urgencias.Application.ModulosExternos;
using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Application.Repositorios;
using Urgencias.Domain.Comun;
using Urgencias.Domain.Entidades;
using Urgencias.Domain.Enums;
using Xunit;

namespace Urgencias.Tests.CasosUso;

/// <summary>
/// Consultas (queries) a módulos externos: catálogos de Imagenología y Almacén,
/// disponibilidad de sangre y estado de un estudio de imagen.
/// </summary>
public sealed class ConsultasModulosExternosHandlerTests
{
    private const string Folio = "URG-20261211-00000201";
    private const string FolioImagen = "IMG-20261211-0001";

    private readonly IImagenologiaCliente _imagenologia = Substitute.For<IImagenologiaCliente>();
    private readonly IAlmacenCliente _almacen = Substitute.For<IAlmacenCliente>();
    private readonly IBancoDeSangreCliente _banco = Substitute.For<IBancoDeSangreCliente>();
    private readonly IIngresoUrgenciasRepositorio _ingresos = Substitute.For<IIngresoUrgenciasRepositorio>();

    // ---------- Catálogo de estudios (Imagenología) ----------

    [Fact]
    public async Task CatalogoEstudios_ImagenologiaResponde_DevuelveElCatalogo()
    {
        IReadOnlyList<EstudioCatalogoDto> catalogo =
        [
            new("RX-TORAX", "Radiografía de tórax", "RX", false, null),
            new("TC-CRANEO", "Tomografía de cráneo", "TC", true, "Ayuno de 4 horas")
        ];
        _imagenologia.ObtenerCatalogoAsync(Arg.Any<CancellationToken>()).Returns(catalogo);

        var resultado = await new ConsultarCatalogoEstudiosHandler(_imagenologia)
            .Handle(new ConsultarCatalogoEstudiosQuery(), CancellationToken.None);

        Assert.True(resultado.Exito);
        Assert.Same(catalogo, resultado.Valor);
    }

    [Fact]
    public async Task CatalogoEstudios_ImagenologiaNoResponde_DevuelveNoDisponible()
    {
        _imagenologia.ObtenerCatalogoAsync(Arg.Any<CancellationToken>())
            .ThrowsAsync(new HttpRequestException("Imagenología caída"));

        var resultado = await new ConsultarCatalogoEstudiosHandler(_imagenologia)
            .Handle(new ConsultarCatalogoEstudiosQuery(), CancellationToken.None);

        Assert.False(resultado.Exito);
        Assert.Equal("IMAGENOLOGIA_NO_DISPONIBLE", resultado.CodigoError);
    }

    // ---------- Catálogo de insumos (Almacén) ----------

    [Fact]
    public async Task CatalogoInsumos_AlmacenResponde_DevuelveElCatalogo()
    {
        IReadOnlyList<InsumoCatalogoDto> catalogo = [new("INS-GASA-10", "Gasa estéril 10 x 10 cm", "paquete")];
        _almacen.ObtenerCatalogoAsync(Arg.Any<CancellationToken>()).Returns(catalogo);

        var resultado = await new ConsultarCatalogoInsumosHandler(_almacen)
            .Handle(new ConsultarCatalogoInsumosQuery(), CancellationToken.None);

        Assert.True(resultado.Exito);
        Assert.Same(catalogo, resultado.Valor);
    }

    [Fact]
    public async Task CatalogoInsumos_AlmacenNoResponde_DevuelveNoDisponible()
    {
        _almacen.ObtenerCatalogoAsync(Arg.Any<CancellationToken>())
            .ThrowsAsync(new TimeoutException("sin respuesta"));

        var resultado = await new ConsultarCatalogoInsumosHandler(_almacen)
            .Handle(new ConsultarCatalogoInsumosQuery(), CancellationToken.None);

        Assert.False(resultado.Exito);
        Assert.Equal("ALMACEN_NO_DISPONIBLE", resultado.CodigoError);
    }

    // ---------- Disponibilidad de sangre (lee de las réplicas secundarias) ----------

    private IngresoUrgencias IngresoConTipoSanguineo()
    {
        var ingreso = new IngresoUrgencias
        {
            Folio = Folio,
            PacienteUuid = Guid.NewGuid(),
            GrupoSanguineo = GrupoSanguineo.O,
            FactorRh = FactorRh.Positivo,
            Estado = EstadoIngresoUrgencias.EnAtencion
        };
        _ingresos.ObtenerPorFolioLecturaAsync(Folio, Arg.Any<CancellationToken>()).Returns(ingreso);
        return ingreso;
    }

    [Fact]
    public async Task Disponibilidad_HayUnidades_ConsultaConElTipoDelPacienteYLeeDeSecundarios()
    {
        IngresoConTipoSanguineo();
        _banco.ConsultarDisponibilidadAsync(
                ComponenteSanguineo.Plaquetas, GrupoSanguineo.O, FactorRh.Positivo, Arg.Any<CancellationToken>())
            .Returns(true);

        var resultado = await new ConsultarDisponibilidadSangreHandler(_ingresos, _banco).Handle(
            new ConsultarDisponibilidadSangreQuery($"  {Folio}  ", ComponenteSanguineo.Plaquetas),
            CancellationToken.None);

        Assert.True(resultado.Exito);
        var valor = resultado.Valor;
        Assert.NotNull(valor);
        Assert.True(valor.Disponible);
        Assert.Equal(CodigosBancoSangre.DeComponente(ComponenteSanguineo.Plaquetas), valor.Componente);
        Assert.Equal(GrupoSanguineo.O, valor.GrupoSanguineo);
        Assert.Equal(FactorRh.Positivo, valor.FactorRh);

        // Es una consulta (CQRS): se lee de la réplica, nunca del Primario.
        await _ingresos.Received(1).ObtenerPorFolioLecturaAsync(Folio, Arg.Any<CancellationToken>());
        await _ingresos.DidNotReceiveWithAnyArgs().ObtenerPorFolioAsync(default!, default);
    }

    [Fact]
    public async Task Disponibilidad_FolioInexistente_NoConsultaABanco()
    {
        _ingresos.ObtenerPorFolioLecturaAsync(Folio, Arg.Any<CancellationToken>()).Returns((IngresoUrgencias?)null);

        var resultado = await new ConsultarDisponibilidadSangreHandler(_ingresos, _banco).Handle(
            new ConsultarDisponibilidadSangreQuery(Folio, ComponenteSanguineo.Eritrocitos),
            CancellationToken.None);

        Assert.False(resultado.Exito);
        Assert.Equal("FOLIO_NO_ENCONTRADO", resultado.CodigoError);
        await _banco.DidNotReceiveWithAnyArgs().ConsultarDisponibilidadAsync(default, default, default, default);
    }

    [Fact]
    public async Task Disponibilidad_BancoNoResponde_DevuelveNoDisponible()
    {
        IngresoConTipoSanguineo();
        _banco.ConsultarDisponibilidadAsync(
                Arg.Any<ComponenteSanguineo>(), Arg.Any<GrupoSanguineo?>(), Arg.Any<FactorRh?>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new TaskCanceledException("timeout"));

        var resultado = await new ConsultarDisponibilidadSangreHandler(_ingresos, _banco).Handle(
            new ConsultarDisponibilidadSangreQuery(Folio, ComponenteSanguineo.Eritrocitos),
            CancellationToken.None);

        Assert.False(resultado.Exito);
        Assert.Equal("BANCO_NO_DISPONIBLE", resultado.CodigoError);
    }

    // ---------- Estado de un estudio de imagen ----------

    [Fact]
    public async Task EstadoEstudio_ImagenologiaLoConoce_DevuelveElEstado()
    {
        var estado = new EstadoEstudioImagenDto(
            FolioImagen, "RADIOGRAFIA", CodigosImagenologia.EstadoProgramada, null, null, null, null);
        _imagenologia.ConsultarSolicitudAsync(FolioImagen, Arg.Any<CancellationToken>()).Returns(estado);

        var resultado = await new ConsultarEstudioImagenHandler(_imagenologia)
            .Handle(new ConsultarEstudioImagenQuery($" {FolioImagen} "), CancellationToken.None);

        Assert.True(resultado.Exito);
        Assert.Same(estado, resultado.Valor);
    }

    [Fact]
    public async Task EstadoEstudio_ImagenologiaNoResponde_DevuelveNoDisponible()
    {
        _imagenologia.ConsultarSolicitudAsync(FolioImagen, Arg.Any<CancellationToken>())
            .ThrowsAsync(new HttpRequestException("Servicio no disponible", null, HttpStatusCode.ServiceUnavailable));

        var resultado = await new ConsultarEstudioImagenHandler(_imagenologia)
            .Handle(new ConsultarEstudioImagenQuery(FolioImagen), CancellationToken.None);

        Assert.False(resultado.Exito);
        Assert.Equal("IMAGENOLOGIA_NO_DISPONIBLE", resultado.CodigoError);
    }
}
