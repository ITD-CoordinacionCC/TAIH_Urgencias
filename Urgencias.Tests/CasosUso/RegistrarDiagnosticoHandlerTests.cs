using NSubstitute;
using Urgencias.Application.CasosUso.Valoracion.BuscarDiagnosticosCie10;
using Urgencias.Application.CasosUso.Valoracion.RegistrarDiagnostico;
using Urgencias.Application.Comun.Seguridad;
using Urgencias.Application.Repositorios;
using Urgencias.Domain.Constantes;
using Urgencias.Domain.Entidades;
using Urgencias.Domain.Enums;
using Xunit;

namespace Urgencias.Tests.CasosUso;

public sealed class RegistrarDiagnosticoHandlerTests
{
    private readonly IIngresoUrgenciasRepositorio _ingresos = Substitute.For<IIngresoUrgenciasRepositorio>();
    private readonly IRegistroClinicoRepositorio _registroClinico = Substitute.For<IRegistroClinicoRepositorio>();
    private readonly ICatalogoCie10Repositorio _catalogo = Substitute.For<ICatalogoCie10Repositorio>();
    private readonly IUsuarioActual _usuario = Substitute.For<IUsuarioActual>();

    private readonly DiagnosticoCie10 _infarto =
        DiagnosticoCie10.Crear("I21.9", "Infarto agudo del miocardio, sin otra especificación");

    public RegistrarDiagnosticoHandlerTests()
    {
        _usuario.UsuarioId.Returns("med-01");
        _usuario.PersonalUuid.Returns((Guid?)Guid.NewGuid());
        _usuario.Rol.Returns(RolesUrgencias.Medico);
        _catalogo.ObtenerPorCodigoAsync("I21.9", Arg.Any<CancellationToken>()).Returns(_infarto);
    }

    private RegistrarDiagnosticoHandler CrearHandler() =>
        new(_ingresos, _registroClinico, _catalogo, _usuario);

    private IngresoUrgencias CrearIngreso(EstadoIngresoUrgencias estado)
    {
        var ingreso = new IngresoUrgencias
        {
            Folio = "URG-20261210-00000002",
            PacienteUuid = Guid.NewGuid(),
            Estado = estado
        };

        _ingresos.ObtenerPorFolioAsync(ingreso.Folio, Arg.Any<CancellationToken>()).Returns(ingreso);
        return ingreso;
    }

    [Fact]
    public async Task Handle_IngresoEnAtencionYCodigoValido_GuardaCie10EnCampoAparte()
    {
        var ingreso = CrearIngreso(EstadoIngresoUrgencias.EnAtencion);
        _registroClinico.AgregarDiagnosticoAsync(ingreso.Id, Arg.Any<RegistroDiagnostico>(), Arg.Any<CancellationToken>())
            .Returns(true);

        var resultado = await CrearHandler().Handle(
            new RegistrarDiagnosticoCommand(ingreso.Folio, "I21.9", TipoDiagnostico.Principal, CertezaDiagnostico.Presuntivo, "Dolor opresivo de 40 min"),
            CancellationToken.None);

        Assert.True(resultado.Exito);
        Assert.Equal("I21.9", resultado.Valor!.CodigoCie10);
        Assert.Equal(_infarto.Descripcion, resultado.Valor.DescripcionCie10);

        await _registroClinico.Received(1).AgregarDiagnosticoAsync(
            ingreso.Id,
            Arg.Is<RegistroDiagnostico>(d =>
                d.CodigoCie10 == "I21.9" &&
                d.DescripcionCie10 == _infarto.Descripcion &&
                d.Tipo == TipoDiagnostico.Principal &&
                d.Certeza == CertezaDiagnostico.Presuntivo &&
                d.RegistradoPor == "med-01"),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_FolioInexistente_DevuelveFolioNoEncontrado()
    {
        _ingresos.ObtenerPorFolioAsync("URG-NO-EXISTE", Arg.Any<CancellationToken>()).Returns((IngresoUrgencias?)null);

        var resultado = await CrearHandler().Handle(
            new RegistrarDiagnosticoCommand("URG-NO-EXISTE", "I21.9", TipoDiagnostico.Principal, CertezaDiagnostico.Presuntivo),
            CancellationToken.None);

        Assert.False(resultado.Exito);
        Assert.Equal("FOLIO_NO_ENCONTRADO", resultado.CodigoError);
    }

    [Fact]
    public async Task Handle_SinValoracionIniciada_DevuelveValoracionNoIniciada()
    {
        var ingreso = CrearIngreso(EstadoIngresoUrgencias.EnEsperaDeAtencion);

        var resultado = await CrearHandler().Handle(
            new RegistrarDiagnosticoCommand(ingreso.Folio, "I21.9", TipoDiagnostico.Principal, CertezaDiagnostico.Presuntivo),
            CancellationToken.None);

        Assert.False(resultado.Exito);
        Assert.Equal("VALORACION_NO_INICIADA", resultado.CodigoError);
        await _registroClinico.DidNotReceiveWithAnyArgs().AgregarDiagnosticoAsync(Guid.Empty, default!, default);
    }

    [Fact]
    public async Task Handle_CodigoFueraDelCatalogo_DevuelveCie10NoEncontrado()
    {
        var ingreso = CrearIngreso(EstadoIngresoUrgencias.EnAtencion);
        _catalogo.ObtenerPorCodigoAsync("Z99.9", Arg.Any<CancellationToken>()).Returns((DiagnosticoCie10?)null);

        var resultado = await CrearHandler().Handle(
            new RegistrarDiagnosticoCommand(ingreso.Folio, "Z99.9", TipoDiagnostico.Principal, CertezaDiagnostico.Definitivo),
            CancellationToken.None);

        Assert.False(resultado.Exito);
        Assert.Equal("CIE10_NO_ENCONTRADO", resultado.CodigoError);
    }

    [Fact]
    public async Task Handle_MismoCodigoYCertezaYaRegistrado_DevuelveDuplicado()
    {
        var ingreso = CrearIngreso(EstadoIngresoUrgencias.EnAtencion);
        ingreso.Diagnosticos.Add(new RegistroDiagnostico
        {
            CodigoCie10 = "I21.9",
            DescripcionCie10 = _infarto.Descripcion,
            Tipo = TipoDiagnostico.Principal,
            Certeza = CertezaDiagnostico.Presuntivo
        });

        var resultado = await CrearHandler().Handle(
            new RegistrarDiagnosticoCommand(ingreso.Folio, "I21.9", TipoDiagnostico.Principal, CertezaDiagnostico.Presuntivo),
            CancellationToken.None);

        Assert.False(resultado.Exito);
        Assert.Equal("DIAGNOSTICO_DUPLICADO", resultado.CodigoError);
    }

    [Fact]
    public async Task Handle_IngresoEgresadoDuranteElRegistro_DevuelveIngresoNoActivo()
    {
        var ingreso = CrearIngreso(EstadoIngresoUrgencias.EnAtencion);
        _registroClinico.AgregarDiagnosticoAsync(ingreso.Id, Arg.Any<RegistroDiagnostico>(), Arg.Any<CancellationToken>())
            .Returns(false);

        var resultado = await CrearHandler().Handle(
            new RegistrarDiagnosticoCommand(ingreso.Folio, "I21.9", TipoDiagnostico.Principal, CertezaDiagnostico.Definitivo),
            CancellationToken.None);

        Assert.False(resultado.Exito);
        Assert.Equal("INGRESO_NO_ACTIVO", resultado.CodigoError);
    }

    [Fact]
    public async Task BuscarCie10_DevuelveCodigoYDescripcionSinIdInterno()
    {
        _catalogo.BuscarAsync("infarto", 20, Arg.Any<CancellationToken>())
            .Returns(new List<DiagnosticoCie10> { _infarto });

        var handler = new BuscarDiagnosticosCie10Handler(_catalogo);
        var resultado = await handler.Handle(new BuscarDiagnosticosCie10Query(" infarto "), CancellationToken.None);

        Assert.True(resultado.Exito);
        var unico = Assert.Single(resultado.Valor!);
        Assert.Equal("I21.9", unico.Codigo);
        Assert.Equal(_infarto.Descripcion, unico.Descripcion);
    }

    [Fact]
    public async Task Handle_SegundoPrincipalConMismaCerteza_DevuelvePrincipalYaRegistrado()
    {
        var ingreso = CrearIngreso(EstadoIngresoUrgencias.EnAtencion);
        ingreso.Diagnosticos.Add(new RegistroDiagnostico
        {
            CodigoCie10 = "R07.4",
            DescripcionCie10 = "Dolor en el pecho, no especificado",
            Tipo = TipoDiagnostico.Principal,
            Certeza = CertezaDiagnostico.Presuntivo
        });

        var resultado = await CrearHandler().Handle(
            new RegistrarDiagnosticoCommand(ingreso.Folio, "I21.9", TipoDiagnostico.Principal, CertezaDiagnostico.Presuntivo),
            CancellationToken.None);

        Assert.False(resultado.Exito);
        Assert.Equal("DIAGNOSTICO_PRINCIPAL_YA_REGISTRADO", resultado.CodigoError);
        await _registroClinico.DidNotReceiveWithAnyArgs().AgregarDiagnosticoAsync(Guid.Empty, default!, default);
    }

    [Fact]
    public async Task Handle_PresuntivoConfirmadoComoDefinitivo_SeRegistra()
    {
        var ingreso = CrearIngreso(EstadoIngresoUrgencias.EnAtencion);
        ingreso.Diagnosticos.Add(new RegistroDiagnostico
        {
            CodigoCie10 = "I21.9",
            DescripcionCie10 = _infarto.Descripcion,
            Tipo = TipoDiagnostico.Principal,
            Certeza = CertezaDiagnostico.Presuntivo
        });
        _registroClinico.AgregarDiagnosticoAsync(ingreso.Id, Arg.Any<RegistroDiagnostico>(), Arg.Any<CancellationToken>())
            .Returns(true);

        var resultado = await CrearHandler().Handle(
            new RegistrarDiagnosticoCommand(ingreso.Folio, "I21.9", TipoDiagnostico.Principal, CertezaDiagnostico.Definitivo),
            CancellationToken.None);

        Assert.True(resultado.Exito);
        Assert.Equal(CertezaDiagnostico.Definitivo, resultado.Valor!.Certeza);
    }
}
