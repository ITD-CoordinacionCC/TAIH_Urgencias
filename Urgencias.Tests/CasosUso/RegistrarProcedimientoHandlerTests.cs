using NSubstitute;
using Urgencias.Application.CasosUso.Procedimientos.RegistrarProcedimiento;
using Urgencias.Application.Comun.Seguridad;
using Urgencias.Application.Repositorios;
using Urgencias.Domain.Constantes;
using Urgencias.Domain.Entidades;
using Urgencias.Domain.Enums;
using Xunit;

namespace Urgencias.Tests.CasosUso;

public sealed class RegistrarProcedimientoHandlerTests
{
    private readonly IIngresoUrgenciasRepositorio _ingresos = Substitute.For<IIngresoUrgenciasRepositorio>();
    private readonly IRegistroClinicoRepositorio _registroClinico = Substitute.For<IRegistroClinicoRepositorio>();
    private readonly IUsuarioActual _usuario = Substitute.For<IUsuarioActual>();

    public RegistrarProcedimientoHandlerTests()
    {
        _usuario.UsuarioId.Returns("med-01");
        _usuario.Rol.Returns(RolesUrgencias.Medico);
    }

    private RegistrarProcedimientoHandler CrearHandler() => new(_ingresos, _registroClinico, _usuario);

    private IngresoUrgencias CrearIngreso(EstadoIngresoUrgencias estado)
    {
        var ingreso = new IngresoUrgencias
        {
            Folio = "URG-20261210-00000005",
            PacienteUuid = Guid.NewGuid(),
            Estado = estado
        };

        _ingresos.ObtenerPorFolioAsync(ingreso.Folio, Arg.Any<CancellationToken>()).Returns(ingreso);
        return ingreso;
    }

    [Fact]
    public async Task Handle_IngresoEnAtencion_RegistraProcedimiento()
    {
        var ingreso = CrearIngreso(EstadoIngresoUrgencias.EnAtencion);
        _registroClinico.AgregarProcedimientoAsync(ingreso.Id, Arg.Any<RegistroProcedimiento>(), Arg.Any<CancellationToken>())
            .Returns(true);

        var resultado = await CrearHandler().Handle(
            new RegistrarProcedimientoCommand(ingreso.Folio, TipoProcedimiento.Sutura, RegionAnatomica: "Antebrazo izquierdo"),
            CancellationToken.None);

        Assert.True(resultado.Exito);
        await _registroClinico.Received(1).AgregarProcedimientoAsync(
            ingreso.Id,
            Arg.Is<RegistroProcedimiento>(p =>
                p.Tipo == TipoProcedimiento.Sutura &&
                p.RegionAnatomica == "Antebrazo izquierdo" &&
                p.RegistradoPor == "med-01"),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_SinValoracionIniciada_DevuelveValoracionNoIniciada()
    {
        var ingreso = CrearIngreso(EstadoIngresoUrgencias.EnEsperaDeAtencion);

        var resultado = await CrearHandler().Handle(
            new RegistrarProcedimientoCommand(ingreso.Folio, TipoProcedimiento.Curacion),
            CancellationToken.None);

        Assert.False(resultado.Exito);
        Assert.Equal("VALORACION_NO_INICIADA", resultado.CodigoError);
        await _registroClinico.DidNotReceiveWithAnyArgs().AgregarProcedimientoAsync(Guid.Empty, default!, default);
    }

    [Fact]
    public async Task Handle_FolioInexistente_DevuelveFolioNoEncontrado()
    {
        _ingresos.ObtenerPorFolioAsync("URG-NO-EXISTE", Arg.Any<CancellationToken>()).Returns((IngresoUrgencias?)null);

        var resultado = await CrearHandler().Handle(
            new RegistrarProcedimientoCommand("URG-NO-EXISTE", TipoProcedimiento.Curacion),
            CancellationToken.None);

        Assert.False(resultado.Exito);
        Assert.Equal("FOLIO_NO_ENCONTRADO", resultado.CodigoError);
    }
}
