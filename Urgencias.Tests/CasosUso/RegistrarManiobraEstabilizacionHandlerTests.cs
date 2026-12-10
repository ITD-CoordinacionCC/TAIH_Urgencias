using NSubstitute;
using Urgencias.Application.CasosUso.Estabilizacion.RegistrarManiobraEstabilizacion;
using Urgencias.Application.Comun.Seguridad;
using Urgencias.Application.Repositorios;
using Urgencias.Domain.Constantes;
using Urgencias.Domain.Entidades;
using Urgencias.Domain.Enums;
using Xunit;

namespace Urgencias.Tests.CasosUso;

public sealed class RegistrarManiobraEstabilizacionHandlerTests
{
    private readonly IIngresoUrgenciasRepositorio _ingresos = Substitute.For<IIngresoUrgenciasRepositorio>();
    private readonly IRegistroClinicoRepositorio _registroClinico = Substitute.For<IRegistroClinicoRepositorio>();
    private readonly IUsuarioActual _usuario = Substitute.For<IUsuarioActual>();

    public RegistrarManiobraEstabilizacionHandlerTests()
    {
        _usuario.UsuarioId.Returns("enf-01");
        _usuario.Rol.Returns(RolesUrgencias.Enfermeria);
        _usuario.PersonalUuid.Returns((Guid?)Guid.NewGuid());
    }

    private RegistrarManiobraEstabilizacionHandler CrearHandler() => new(_ingresos, _registroClinico, _usuario);

    private IngresoUrgencias CrearIngreso(EstadoIngresoUrgencias estado, bool? embarazada = null)
    {
        var ingreso = new IngresoUrgencias
        {
            Folio = "URG-20261210-00000004",
            PacienteUuid = Guid.NewGuid(),
            HoraLlegadaUtc = DateTimeOffset.UtcNow.AddMinutes(-20),
            EstaEmbarazada = embarazada,
            Estado = estado
        };

        _ingresos.ObtenerPorFolioAsync(ingreso.Folio, Arg.Any<CancellationToken>()).Returns(ingreso);
        _registroClinico.AgregarManiobraAsync(ingreso.Id, Arg.Any<RegistroManiobraEstabilizacion>(), Arg.Any<CancellationToken>())
            .Returns(true);
        return ingreso;
    }

    private static RegistrarManiobraEstabilizacionCommand CrearComando(
        string folio,
        CodigoActivado codigo = CodigoActivado.Ninguno,
        DateTimeOffset? inicio = null) =>
        new(folio,
            TipoManiobraEstabilizacion.ReanimacionCardiopulmonar,
            inicio ?? DateTimeOffset.UtcNow.AddMinutes(-10),
            ResultadoManiobra.Estabilizado,
            DateTimeOffset.UtcNow.AddMinutes(-2),
            codigo);

    [Fact]
    public async Task Handle_PacienteRojoAntesDeLaValoracion_RegistraManiobra()
    {
        // Un paciente en rojo se estabiliza aunque todavía no se haya iniciado la valoración (CU11).
        var ingreso = CrearIngreso(EstadoIngresoUrgencias.EnEsperaDeAtencion);

        var resultado = await CrearHandler().Handle(CrearComando(ingreso.Folio), CancellationToken.None);

        Assert.True(resultado.Exito);
        await _registroClinico.Received(1).AgregarManiobraAsync(
            ingreso.Id,
            Arg.Is<RegistroManiobraEstabilizacion>(m =>
                m.Tipo == TipoManiobraEstabilizacion.ReanimacionCardiopulmonar &&
                m.RegistradoPor == "enf-01" &&
                m.RolRegistro == RolesUrgencias.Enfermeria),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_IngresoEgresado_DevuelveIngresoNoActivo()
    {
        var ingreso = CrearIngreso(EstadoIngresoUrgencias.Egresado);

        var resultado = await CrearHandler().Handle(CrearComando(ingreso.Folio), CancellationToken.None);

        Assert.False(resultado.Exito);
        Assert.Equal("INGRESO_NO_ACTIVO", resultado.CodigoError);
        await _registroClinico.DidNotReceiveWithAnyArgs().AgregarManiobraAsync(Guid.Empty, default!, default);
    }

    [Fact]
    public async Task Handle_CodigoMaterEnPacienteNoEmbarazada_DevuelveCodigoMaterNoAplica()
    {
        var ingreso = CrearIngreso(EstadoIngresoUrgencias.EnAtencion, embarazada: false);

        var resultado = await CrearHandler().Handle(
            CrearComando(ingreso.Folio, CodigoActivado.CodigoMater), CancellationToken.None);

        Assert.False(resultado.Exito);
        Assert.Equal("CODIGO_MATER_NO_APLICA", resultado.CodigoError);
    }

    [Fact]
    public async Task Handle_CodigoMaterSinDatoDeEmbarazo_SeRegistra()
    {
        // Si no se sabe si está embarazada, no se bloquea el Código Mater.
        var ingreso = CrearIngreso(EstadoIngresoUrgencias.EnAtencion, embarazada: null);

        var resultado = await CrearHandler().Handle(
            CrearComando(ingreso.Folio, CodigoActivado.CodigoMater), CancellationToken.None);

        Assert.True(resultado.Exito);
        Assert.Equal(CodigoActivado.CodigoMater, resultado.Valor!.CodigoActivado);
    }

    [Fact]
    public async Task Handle_InicioAntesDeLaLlegada_DevuelveManiobraAntesDelIngreso()
    {
        var ingreso = CrearIngreso(EstadoIngresoUrgencias.EnAtencion);

        var resultado = await CrearHandler().Handle(
            CrearComando(ingreso.Folio, inicio: DateTimeOffset.UtcNow.AddHours(-3)), CancellationToken.None);

        Assert.False(resultado.Exito);
        Assert.Equal("MANIOBRA_ANTES_DEL_INGRESO", resultado.CodigoError);
    }
}
