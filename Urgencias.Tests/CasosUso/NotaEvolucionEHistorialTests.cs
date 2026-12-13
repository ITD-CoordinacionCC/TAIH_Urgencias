using NSubstitute;
using Urgencias.Application.CasosUso.Atencion.ConsultarHistorialAtencion;
using Urgencias.Application.CasosUso.Atencion.RegistrarNotaEvolucion;
using Urgencias.Application.Comun.Seguridad;
using Urgencias.Application.Repositorios;
using Urgencias.Domain.Entidades;
using Urgencias.Domain.Enums;
using Xunit;

namespace Urgencias.Tests.CasosUso;

/// <summary>Pruebas de CU27 (nota de evolución) y CU28 (historial de atención), Persona C.</summary>
public sealed class NotaEvolucionEHistorialTests
{
    private static readonly DateTimeOffset Base = new(2026, 12, 10, 18, 0, 0, TimeSpan.Zero);

    private readonly IIngresoUrgenciasRepositorio _repo = Substitute.For<IIngresoUrgenciasRepositorio>();
    private readonly IRegistroClinicoRepositorio _registro = Substitute.For<IRegistroClinicoRepositorio>();
    private readonly IUsuarioActual _usuario = Substitute.For<IUsuarioActual>();

    public NotaEvolucionEHistorialTests()
    {
        _usuario.UsuarioId.Returns("dev-medico");
        _usuario.Nombre.Returns("Dra. Prueba");
        _usuario.PersonalUuid.Returns(Guid.Parse("6f1d2c3b-0a4e-4b5f-8c6d-7e8f9a0b1c23"));
        _registro.AgregarNotaEvolucionAsync(Arg.Any<Guid>(), Arg.Any<NotaEvolucion>(), Arg.Any<CancellationToken>()).Returns(true);
    }

    private static IngresoUrgencias IngresoEnAtencion(string folio, bool conNotaInicial = true)
    {
        var ingreso = new IngresoUrgencias
        {
            Folio = folio,
            NombrePaciente = "Paciente Prueba",
            MotivoConsulta = "Fiebre y tos",
            HoraLlegadaUtc = Base,
            Estado = EstadoIngresoUrgencias.EnAtencion
        };

        ingreso.SignosVitales.Add(new RegistroSignosVitales
        {
            PresionSistolicaMmHg = 110, PresionDiastolicaMmHg = 70, FrecuenciaCardiacaLpm = 102,
            FrecuenciaRespiratoriaRpm = 24, TemperaturaCelsius = 38.6m, SaturacionOxigenoPorcentaje = 91,
            EscalaGlasgow = 15, EscalaDolorEva = 3, RegistradoPor = "dev-enfermeria", FechaRegistroUtc = Base.AddMinutes(5)
        });
        ingreso.HistorialTriage.Add(new RegistroClasificacionTriage
        {
            Prioridad = PrioridadTriage.Naranja, Justificacion = "Hipoxemia", ClasificadoPor = "dev-enfermeria",
            FechaClasificacionUtc = Base.AddMinutes(6)
        });
        ingreso.Valoracion = new ValoracionMedica { MedicoNombre = "Dra. Prueba", FechaInicioUtc = Base.AddMinutes(20), AntecedentesConsultados = true };
        ingreso.Diagnosticos.Add(new RegistroDiagnostico
        {
            CodigoCie10 = "J18.9", DescripcionCie10 = "Neumonía, no especificada", Tipo = TipoDiagnostico.Principal,
            Certeza = CertezaDiagnostico.Presuntivo, RegistradoPor = "dev-medico", FechaRegistroUtc = Base.AddMinutes(25)
        });

        if (conNotaInicial)
        {
            ingreso.NotaInicial = new NotaInicialUrgencias
            {
                PlanTratamiento = "Antibiótico IV", Pronostico = "Reservado", MedicoNombre = "Dra. Prueba",
                FechaRegistroUtc = Base.AddMinutes(30)
            };
        }

        return ingreso;
    }

    private RegistrarNotaEvolucionHandler CrearHandler() => new(_repo, _registro, _usuario);

    private static RegistrarNotaEvolucionCommand Comando(string folio) =>
        new(folio, "Mejora la saturación con oxígeno", "Continuar antibiótico", "Favorable", "Rx con consolidación basal derecha");

    [Fact]
    public async Task Evolucion_ConNotaInicial_GuardaConSignosYDiagnosticosDelIngreso()
    {
        var ingreso = IngresoEnAtencion("URG-20261210-60000001");
        _repo.ObtenerPorFolioAsync(ingreso.Folio, Arg.Any<CancellationToken>()).Returns(ingreso);

        var resultado = await CrearHandler().Handle(Comando(ingreso.Folio), CancellationToken.None);

        Assert.True(resultado.Exito);
        Assert.Equal(1, resultado.Valor!.TotalNotasEvolucion);
        Assert.True(resultado.Valor.IncluyeSignosVitales);
        Assert.Equal("J18.9", Assert.Single(resultado.Valor.DiagnosticosCie10));

        await _registro.Received(1).AgregarNotaEvolucionAsync(
            ingreso.Id,
            Arg.Is<NotaEvolucion>(n =>
                n.Evolucion == "Mejora la saturación con oxígeno" &&
                n.SignosVitales != null && n.SignosVitales.SaturacionOxigenoPorcentaje == 91 &&
                n.Diagnosticos.Count == 1 &&
                n.MedicoNombre == "Dra. Prueba" &&
                n.PersonalUuid != null),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Evolucion_SinNotaInicial_PideRegistrarlaPrimero()
    {
        var ingreso = IngresoEnAtencion("URG-20261210-60000002", conNotaInicial: false);
        _repo.ObtenerPorFolioAsync(ingreso.Folio, Arg.Any<CancellationToken>()).Returns(ingreso);

        var resultado = await CrearHandler().Handle(Comando(ingreso.Folio), CancellationToken.None);

        Assert.False(resultado.Exito);
        Assert.Equal("NOTA_INICIAL_REQUERIDA", resultado.CodigoError);
        await _registro.DidNotReceiveWithAnyArgs().AgregarNotaEvolucionAsync(Guid.Empty, default!, default);
    }

    [Fact]
    public async Task Evolucion_IngresoEgresado_SeRechaza()
    {
        var ingreso = IngresoEnAtencion("URG-20261210-60000003");
        ingreso.Estado = EstadoIngresoUrgencias.Egresado;
        _repo.ObtenerPorFolioAsync(ingreso.Folio, Arg.Any<CancellationToken>()).Returns(ingreso);

        var resultado = await CrearHandler().Handle(Comando(ingreso.Folio), CancellationToken.None);

        Assert.Equal("INGRESO_NO_ACTIVO", resultado.CodigoError);
    }

    [Fact]
    public async Task Evolucion_SinValoracionIniciada_SeRechaza()
    {
        var ingreso = IngresoEnAtencion("URG-20261210-60000004");
        ingreso.Estado = EstadoIngresoUrgencias.EnEsperaDeAtencion;
        _repo.ObtenerPorFolioAsync(ingreso.Folio, Arg.Any<CancellationToken>()).Returns(ingreso);

        var resultado = await CrearHandler().Handle(Comando(ingreso.Folio), CancellationToken.None);

        Assert.Equal("VALORACION_NO_INICIADA", resultado.CodigoError);
    }

    [Fact]
    public async Task Evolucion_FolioInexistente_DevuelveFolioNoEncontrado()
    {
        var resultado = await CrearHandler().Handle(Comando("URG-NO-EXISTE"), CancellationToken.None);

        Assert.Equal("FOLIO_NO_ENCONTRADO", resultado.CodigoError);
    }

    [Fact]
    public async Task Evolucion_SiElFolioSeEgresaAlGuardar_SeInforma()
    {
        var ingreso = IngresoEnAtencion("URG-20261210-60000005");
        _repo.ObtenerPorFolioAsync(ingreso.Folio, Arg.Any<CancellationToken>()).Returns(ingreso);
        _registro.AgregarNotaEvolucionAsync(Arg.Any<Guid>(), Arg.Any<NotaEvolucion>(), Arg.Any<CancellationToken>()).Returns(false);

        var resultado = await CrearHandler().Handle(Comando(ingreso.Folio), CancellationToken.None);

        Assert.Equal("INGRESO_NO_ACTIVO", resultado.CodigoError);
    }

    [Fact]
    public void Validator_CamposVaciosOInyeccion_NoPasan()
    {
        var validator = new RegistrarNotaEvolucionValidator();

        Assert.False(validator.Validate(new RegistrarNotaEvolucionCommand("URG-1", "", "plan", "pron")).IsValid);
        Assert.False(validator.Validate(new RegistrarNotaEvolucionCommand("URG-1", "ev", "", "pron")).IsValid);
        Assert.False(validator.Validate(new RegistrarNotaEvolucionCommand("{\"$gt\":\"\"}", "ev", "plan", "pron")).IsValid);
        Assert.True(validator.Validate(Comando("URG-20261210-60000001")).IsValid);
    }

    [Fact]
    public async Task Historial_DevuelveLineaDeTiempoOrdenadaYLeeDelNodoDeLectura()
    {
        var ingreso = IngresoEnAtencion("URG-20261210-60000010");
        ingreso.NotasEvolucion.Add(new NotaEvolucion
        {
            Evolucion = "Mejoría", PlanTratamiento = "Igual", Pronostico = "Bueno", MedicoNombre = "Dra. Prueba",
            FechaRegistroUtc = Base.AddMinutes(90)
        });
        _repo.ObtenerPorFolioLecturaAsync(ingreso.Folio, Arg.Any<CancellationToken>()).Returns(ingreso);

        var resultado = await new ConsultarHistorialAtencionHandler(_repo)
            .Handle(new ConsultarHistorialAtencionQuery(ingreso.Folio), CancellationToken.None);

        Assert.True(resultado.Exito);
        var tipos = resultado.Valor!.Eventos.Select(e => e.Tipo).ToList();
        Assert.Equal(
            new[]
            {
                ConsultarHistorialAtencionHandler.EventoLlegada,
                ConsultarHistorialAtencionHandler.EventoSignos,
                ConsultarHistorialAtencionHandler.EventoTriage,
                ConsultarHistorialAtencionHandler.EventoValoracion,
                ConsultarHistorialAtencionHandler.EventoDiagnostico,
                ConsultarHistorialAtencionHandler.EventoNotaInicial,
                ConsultarHistorialAtencionHandler.EventoNotaEvolucion
            },
            tipos);
        Assert.Contains("SpO2 91%", resultado.Valor.Eventos[1].Detalle);
        Assert.Contains("38.6", resultado.Valor.Eventos[1].Detalle);
        await _repo.DidNotReceiveWithAnyArgs().ObtenerPorFolioAsync(default!, default);
    }

    [Fact]
    public async Task Historial_FolioEgresado_TambienSeConsulta()
    {
        var ingreso = IngresoEnAtencion("URG-20261210-60000011");
        ingreso.Estado = EstadoIngresoUrgencias.Egresado;
        _repo.ObtenerPorFolioLecturaAsync(ingreso.Folio, Arg.Any<CancellationToken>()).Returns(ingreso);

        var resultado = await new ConsultarHistorialAtencionHandler(_repo)
            .Handle(new ConsultarHistorialAtencionQuery(ingreso.Folio), CancellationToken.None);

        Assert.True(resultado.Exito);
        Assert.Equal(EstadoIngresoUrgencias.Egresado, resultado.Valor!.Estado);
    }

    [Fact]
    public async Task Historial_FolioInexistente_DevuelveFolioNoEncontrado()
    {
        var resultado = await new ConsultarHistorialAtencionHandler(_repo)
            .Handle(new ConsultarHistorialAtencionQuery("URG-NO-EXISTE"), CancellationToken.None);

        Assert.Equal("FOLIO_NO_ENCONTRADO", resultado.CodigoError);
    }
}
