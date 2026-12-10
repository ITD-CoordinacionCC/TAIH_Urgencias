using NSubstitute;
using Urgencias.Application.CasosUso.Valoracion.RegistrarNotaInicial;
using Urgencias.Application.Comun.Seguridad;
using Urgencias.Application.Repositorios;
using Urgencias.Domain.Constantes;
using Urgencias.Domain.Entidades;
using Urgencias.Domain.Enums;
using Xunit;

namespace Urgencias.Tests.CasosUso;

public sealed class RegistrarNotaInicialHandlerTests
{
    private readonly IIngresoUrgenciasRepositorio _ingresos = Substitute.For<IIngresoUrgenciasRepositorio>();
    private readonly IRegistroClinicoRepositorio _registroClinico = Substitute.For<IRegistroClinicoRepositorio>();
    private readonly IUsuarioActual _usuario = Substitute.For<IUsuarioActual>();

    public RegistrarNotaInicialHandlerTests()
    {
        _usuario.UsuarioId.Returns("med-01");
        _usuario.Nombre.Returns("Dra. Prueba");
        _usuario.PersonalUuid.Returns((Guid?)Guid.NewGuid());
        _usuario.Rol.Returns(RolesUrgencias.Medico);
    }

    private RegistrarNotaInicialHandler CrearHandler() => new(_ingresos, _registroClinico, _usuario);

    private static RegistrarNotaInicialCommand CrearComando(string folio) =>
        new(folio,
            "Dolor torácico opresivo de 40 minutos",
            "Diaforético, ruidos cardiacos rítmicos",
            "Antiagregante y monitoreo continuo",
            "Reservado a evolución",
            "Consciente y orientado");

    private IngresoUrgencias CrearIngreso(EstadoIngresoUrgencias estado, bool conDiagnostico = true)
    {
        var ingreso = new IngresoUrgencias
        {
            Folio = "URG-20261210-00000003",
            PacienteUuid = Guid.NewGuid(),
            MotivoConsulta = "Dolor en el pecho",
            Estado = estado
        };

        if (conDiagnostico)
        {
            ingreso.Diagnosticos.Add(new RegistroDiagnostico
            {
                CodigoCie10 = "I21.9",
                DescripcionCie10 = "Infarto agudo del miocardio, sin otra especificación",
                Tipo = TipoDiagnostico.Principal,
                Certeza = CertezaDiagnostico.Presuntivo
            });
        }

        _ingresos.ObtenerPorFolioAsync(ingreso.Folio, Arg.Any<CancellationToken>()).Returns(ingreso);
        return ingreso;
    }

    [Fact]
    public async Task Handle_IngresoEnAtencionConDiagnostico_GuardaNotaConUltimosSignosYCie10()
    {
        var ingreso = CrearIngreso(EstadoIngresoUrgencias.EnAtencion);
        ingreso.SignosVitales.Add(new RegistroSignosVitales { FrecuenciaCardiacaLpm = 120, FechaRegistroUtc = DateTimeOffset.UtcNow.AddMinutes(-30) });
        ingreso.SignosVitales.Add(new RegistroSignosVitales { FrecuenciaCardiacaLpm = 95, FechaRegistroUtc = DateTimeOffset.UtcNow.AddMinutes(-5) });

        _registroClinico.RegistrarNotaInicialAsync(ingreso.Id, Arg.Any<NotaInicialUrgencias>(), Arg.Any<CancellationToken>())
            .Returns(true);

        var resultado = await CrearHandler().Handle(CrearComando(ingreso.Folio), CancellationToken.None);

        Assert.True(resultado.Exito);
        Assert.Equal("Dolor en el pecho", resultado.Valor!.MotivoAtencion);
        Assert.Equal("I21.9", Assert.Single(resultado.Valor.DiagnosticosCie10));
        Assert.True(resultado.Valor.IncluyeSignosVitales);

        await _registroClinico.Received(1).RegistrarNotaInicialAsync(
            ingreso.Id,
            Arg.Is<NotaInicialUrgencias>(n =>
                n.SignosVitales != null &&
                n.SignosVitales.FrecuenciaCardiacaLpm == 95 &&
                n.Diagnosticos.Count == 1 &&
                n.Diagnosticos[0].Tipo == TipoDiagnostico.Principal &&
                n.RegistradoPor == "med-01" &&
                n.MedicoNombre == "Dra. Prueba"),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_FolioInexistente_DevuelveFolioNoEncontrado()
    {
        _ingresos.ObtenerPorFolioAsync("URG-NO-EXISTE", Arg.Any<CancellationToken>()).Returns((IngresoUrgencias?)null);

        var resultado = await CrearHandler().Handle(CrearComando("URG-NO-EXISTE"), CancellationToken.None);

        Assert.False(resultado.Exito);
        Assert.Equal("FOLIO_NO_ENCONTRADO", resultado.CodigoError);
    }

    [Fact]
    public async Task Handle_SinValoracionIniciada_DevuelveValoracionNoIniciada()
    {
        var ingreso = CrearIngreso(EstadoIngresoUrgencias.EnEsperaDeAtencion);

        var resultado = await CrearHandler().Handle(CrearComando(ingreso.Folio), CancellationToken.None);

        Assert.False(resultado.Exito);
        Assert.Equal("VALORACION_NO_INICIADA", resultado.CodigoError);
        await _registroClinico.DidNotReceiveWithAnyArgs().RegistrarNotaInicialAsync(Guid.Empty, default!, default);
    }

    [Fact]
    public async Task Handle_IngresoEgresado_DevuelveIngresoNoActivo()
    {
        var ingreso = CrearIngreso(EstadoIngresoUrgencias.Egresado);

        var resultado = await CrearHandler().Handle(CrearComando(ingreso.Folio), CancellationToken.None);

        Assert.False(resultado.Exito);
        Assert.Equal("INGRESO_NO_ACTIVO", resultado.CodigoError);
    }

    [Fact]
    public async Task Handle_NotaYaRegistrada_DevuelveNotaInicialYaRegistrada()
    {
        var ingreso = CrearIngreso(EstadoIngresoUrgencias.EnAtencion);
        ingreso.NotaInicial = new NotaInicialUrgencias { MotivoAtencion = "Dolor en el pecho" };

        var resultado = await CrearHandler().Handle(CrearComando(ingreso.Folio), CancellationToken.None);

        Assert.False(resultado.Exito);
        Assert.Equal("NOTA_INICIAL_YA_REGISTRADA", resultado.CodigoError);
        await _registroClinico.DidNotReceiveWithAnyArgs().RegistrarNotaInicialAsync(Guid.Empty, default!, default);
    }

    [Fact]
    public async Task Handle_SinDiagnosticoPrincipal_DevuelveDiagnosticoRequerido()
    {
        var ingreso = CrearIngreso(EstadoIngresoUrgencias.EnAtencion, conDiagnostico: false);
        ingreso.Diagnosticos.Add(new RegistroDiagnostico
        {
            CodigoCie10 = "E11.9",
            DescripcionCie10 = "Diabetes mellitus tipo 2, sin complicaciones",
            Tipo = TipoDiagnostico.Secundario,
            Certeza = CertezaDiagnostico.Definitivo
        });

        var resultado = await CrearHandler().Handle(CrearComando(ingreso.Folio), CancellationToken.None);

        Assert.False(resultado.Exito);
        Assert.Equal("DIAGNOSTICO_REQUERIDO", resultado.CodigoError);
    }

    [Fact]
    public async Task Handle_OtroMedicoLaRegistraPrimero_DevuelveNotaInicialYaRegistrada()
    {
        var ingreso = CrearIngreso(EstadoIngresoUrgencias.EnAtencion);
        _registroClinico.RegistrarNotaInicialAsync(ingreso.Id, Arg.Any<NotaInicialUrgencias>(), Arg.Any<CancellationToken>())
            .Returns(false);

        var resultado = await CrearHandler().Handle(CrearComando(ingreso.Folio), CancellationToken.None);

        Assert.False(resultado.Exito);
        Assert.Equal("NOTA_INICIAL_YA_REGISTRADA", resultado.CodigoError);
    }
}
