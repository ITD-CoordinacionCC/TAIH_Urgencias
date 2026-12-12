using FluentValidation;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Urgencias.Application.CasosUso.Atencion.ConsultarHistorialAtencion;
using Urgencias.Application.CasosUso.Egreso.ConsultarReporteAtencion;
using Urgencias.Application.CasosUso.Egreso.ReenviarReporteAtencion;
using Urgencias.Application.CasosUso.Traslado.ConsultarDisponibilidadPiso;
using Urgencias.Application.CasosUso.Traslado.ConsultarProcedimientosQuirofano;
using Urgencias.Application.CasosUso.Traslado.ConsultarSolicitudCirugia;
using Urgencias.Application.CasosUso.Traslado.ConsultarSolicitudPiso;
using Urgencias.Application.ModulosExternos;
using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Application.Repositorios;
using Urgencias.Domain.Entidades;
using Urgencias.Domain.Enums;
using Xunit;

namespace Urgencias.Tests.CasosUso;

/// <summary>
/// Persona C: armado del reporte de atención (CU29), consultas de Piso y Quirófano cuando el módulo
/// responde o se cae, y validadores de folio de las consultas.
/// </summary>
public sealed class ReporteYConsultasTrasladoTests
{
    private static readonly DateTimeOffset Base = new(2026, 12, 12, 16, 0, 0, TimeSpan.Zero);
    private static readonly Guid Medico = Guid.Parse("6f1d2c3b-0a4e-4b5f-8c6d-7e8f9a0b1c23");
    private static readonly Guid MedicoValoracion = Guid.Parse("7a2e3d4c-1b5f-4c60-9d7e-8f9a0b1c2d34");

    private static IngresoUrgencias IngresoCompleto()
    {
        var ingreso = new IngresoUrgencias
        {
            Folio = "URG-REP-1",
            PacienteUuid = Guid.NewGuid(),
            NombrePaciente = "Paciente Reporte",
            MotivoConsulta = "Dolor torácico",
            HoraLlegadaUtc = Base,
            PrioridadActual = PrioridadTriage.Naranja,
            Valoracion = new ValoracionMedica { MedicoPersonalUuid = MedicoValoracion },
            NotaInicial = new NotaInicialUrgencias
            {
                ResumenInterrogatorio = "Interrogatorio", ExploracionFisica = "Exploración", EstadoMental = "Alerta",
                ResultadosEstudios = "ECG", PlanTratamiento = "Plan", Pronostico = "Reservado", FechaRegistroUtc = Base.AddMinutes(30)
            }
        };

        // Dos tomas de signos: el reporte usa la más reciente.
        ingreso.SignosVitales.Add(new RegistroSignosVitales { PresionSistolicaMmHg = 100, FechaRegistroUtc = Base.AddMinutes(5) });
        ingreso.SignosVitales.Add(new RegistroSignosVitales { PresionSistolicaMmHg = 130, PresionDiastolicaMmHg = 85, FechaRegistroUtc = Base.AddMinutes(50) });

        ingreso.Diagnosticos.Add(new RegistroDiagnostico
        {
            CodigoCie10 = "I21.9", DescripcionCie10 = "Infarto agudo", Tipo = TipoDiagnostico.Principal,
            Certeza = CertezaDiagnostico.Definitivo, FechaRegistroUtc = Base.AddMinutes(20)
        });

        // Se agregan desordenadas para comprobar que el reporte las ordena por fecha.
        ingreso.NotasEvolucion.Add(new NotaEvolucion { Evolucion = "Segunda", PlanTratamiento = "P2", Pronostico = "Bueno", FechaRegistroUtc = Base.AddHours(3) });
        ingreso.NotasEvolucion.Add(new NotaEvolucion { Evolucion = "Primera", PlanTratamiento = "P1", Pronostico = "Reservado", FechaRegistroUtc = Base.AddHours(2) });
        ingreso.Procedimientos.Add(new RegistroProcedimiento { Tipo = TipoProcedimiento.SondaNasogastrica, Descripcion = "SNG", FechaRegistroUtc = Base.AddHours(1) });
        ingreso.Procedimientos.Add(new RegistroProcedimiento { Tipo = TipoProcedimiento.CanalizacionVenosa, FechaRegistroUtc = Base.AddMinutes(10) });

        ingreso.Egreso = new EgresoUrgencias
        {
            Tipo = TipoEgreso.Defuncion,
            MedicoNombre = "Dra. Egreso",
            PersonalUuid = Medico,
            FechaEgresoUtc = Base.AddHours(4),
            IndicacionesEgreso = "Entregar a familiares",
            UnidadDestino = "HGZ 1",
            FolioDestino = "REF-9",
            EstadoEnvioReporte = EgresoUrgencias.EnvioEnviado,
            FolioDocumentoExpediente = "EXP-2026-1",
            Defuncion = new DatosDefuncion
            {
                FechaHoraDefuncionUtc = Base.AddHours(4), CausaDirectaCie10 = "I46.9",
                CausaDirectaDescripcion = "Paro cardiaco", Observaciones = "Sin respuesta a RCP"
            }
        };
        return ingreso;
    }

    // ---- ReporteAtencionMapeo ----

    [Fact]
    public void Construir_Completo_LlevaTodoOrdenadoYLosUltimosSignos()
    {
        var ingreso = IngresoCompleto();

        var r = ReporteAtencionMapeo.Construir(ingreso);

        Assert.Equal(ingreso.Egreso!.ClaveOrigenReporte, r.ClaveOrigen);
        Assert.Equal(Medico, r.MedicoResponsableUuid);
        Assert.Equal("NARANJA", r.PrioridadTriage);
        Assert.Equal("DEFUNCION", r.TipoEgreso);
        Assert.Equal(130, r.SignosVitales!.PresionSistolica);
        Assert.Equal("Alerta", r.NotaInicial!.EstadoMental);
        Assert.Equal(["Primera", "Segunda"], r.NotasEvolucion.Select(n => n.Evolucion));
        Assert.Equal(["CANALIZACION_VENOSA", "SONDA_NASOGASTRICA"], r.Procedimientos.Select(p => p.Tipo));
        Assert.Equal("I21.9", Assert.Single(r.Diagnosticos).CodigoCie10);
        Assert.Equal("I46.9", r.Defuncion!.CausaDirectaCie10);
        Assert.Equal(Medico, r.Defuncion.MedicoCertificaUuid);
        Assert.Equal("REF-9", r.FolioDestino);
    }

    [Fact]
    public void Construir_Minimo_DejaNulosLosApartadosQueNoHay_YUsaAlMedicoDeLaValoracion()
    {
        var ingreso = new IngresoUrgencias
        {
            Folio = "URG-REP-2",
            MotivoConsulta = "Fiebre",
            HoraLlegadaUtc = Base,
            Valoracion = new ValoracionMedica { MedicoPersonalUuid = MedicoValoracion },
            Egreso = new EgresoUrgencias { Tipo = TipoEgreso.AltaDomicilio }
        };

        var r = ReporteAtencionMapeo.Construir(ingreso);

        Assert.Equal(MedicoValoracion, r.MedicoResponsableUuid);
        Assert.Null(r.PrioridadTriage);
        Assert.Null(r.SignosVitales);
        Assert.Null(r.NotaInicial);
        Assert.Null(r.Defuncion);
        Assert.Empty(r.NotasEvolucion);
        Assert.Empty(r.Procedimientos);
        Assert.Equal("ALTA_DOMICILIO", r.TipoEgreso);
    }

    [Fact]
    public void Construir_SinValoracionNiMedicoDeEgreso_NoTieneMedico()
    {
        var ingreso = new IngresoUrgencias { Folio = "URG-REP-3", Egreso = new EgresoUrgencias { Tipo = TipoEgreso.AltaVoluntaria } };

        Assert.Null(ReporteAtencionMapeo.Construir(ingreso).MedicoResponsableUuid);
    }

    [Fact]
    public void Construir_SinEgresoOSinIngreso_Falla()
    {
        Assert.Throws<ArgumentNullException>(() => ReporteAtencionMapeo.Construir(null!));
        Assert.Throws<InvalidOperationException>(() => ReporteAtencionMapeo.Construir(new IngresoUrgencias { Folio = "URG-ACTIVO" }));
    }

    [Theory]
    [InlineData("TrasladoPiso", "TRASLADO_PISO")]
    [InlineData("Defuncion", "DEFUNCION")]
    [InlineData("", "")]
    public void Codigo_ConvierteNombresDeEnumAlFormatoEntreModulos(string nombre, string esperado)
    {
        Assert.Equal(esperado, ReporteAtencionMapeo.Codigo(nombre));
    }

    // ---- ConsultarReporteAtencionHandler ----

    [Fact]
    public async Task ConsultarReporte_FolioInexistente()
    {
        var repo = Substitute.For<IIngresoUrgenciasRepositorio>();
        repo.ObtenerPorFolioLecturaAsync("URG-X", Arg.Any<CancellationToken>()).Returns((IngresoUrgencias?)null);

        var r = await new ConsultarReporteAtencionHandler(repo).Handle(new ConsultarReporteAtencionQuery(" URG-X "), CancellationToken.None);

        Assert.Equal("FOLIO_NO_ENCONTRADO", r.CodigoError);
    }

    [Fact]
    public async Task ConsultarReporte_IngresoActivo_NoTieneReporte()
    {
        var repo = Substitute.For<IIngresoUrgenciasRepositorio>();
        repo.ObtenerPorFolioLecturaAsync("URG-ACT", Arg.Any<CancellationToken>()).Returns(new IngresoUrgencias { Folio = "URG-ACT" });

        var r = await new ConsultarReporteAtencionHandler(repo).Handle(new ConsultarReporteAtencionQuery("URG-ACT"), CancellationToken.None);

        Assert.Equal("INGRESO_NO_EGRESADO", r.CodigoError);
    }

    [Fact]
    public async Task ConsultarReporte_Egresado_DevuelveReporteYEstadoDeEnvio()
    {
        var ingreso = IngresoCompleto();
        var repo = Substitute.For<IIngresoUrgenciasRepositorio>();
        repo.ObtenerPorFolioLecturaAsync(ingreso.Folio, Arg.Any<CancellationToken>()).Returns(ingreso);

        var r = await new ConsultarReporteAtencionHandler(repo).Handle(new ConsultarReporteAtencionQuery(ingreso.Folio), CancellationToken.None);

        Assert.True(r.Exito);
        Assert.Equal("Paciente Reporte", r.Valor!.NombrePaciente);
        Assert.Equal("Dra. Egreso", r.Valor.MedicoEgreso);
        Assert.Equal("EXP-2026-1", r.Valor.FolioDocumentoExpediente);
    }

    // ---- Disponibilidad de Piso y catálogo de Quirófano ----

    public static TheoryData<Exception> FallosDeRed => new()
    {
        new HttpRequestException("caído"),
        new TimeoutException(),
        new TaskCanceledException()
    };

    [Fact]
    public async Task DisponibilidadPiso_Responde()
    {
        var piso = Substitute.For<IPisoHospitalarioCliente>();
        piso.ObtenerDisponibilidadAsync(Arg.Any<CancellationToken>()).Returns(new DisponibilidadPisoDto(3, []));

        var r = await new ConsultarDisponibilidadPisoHandler(piso).Handle(new ConsultarDisponibilidadPisoQuery(), CancellationToken.None);

        Assert.Equal(3, r.Valor!.CamasLibres);
    }

    [Theory]
    [MemberData(nameof(FallosDeRed))]
    public async Task DisponibilidadPiso_ModuloCaido_DevuelveError(Exception fallo)
    {
        var piso = Substitute.For<IPisoHospitalarioCliente>();
        piso.ObtenerDisponibilidadAsync(Arg.Any<CancellationToken>()).ThrowsAsync(fallo);

        var r = await new ConsultarDisponibilidadPisoHandler(piso).Handle(new ConsultarDisponibilidadPisoQuery(), CancellationToken.None);

        Assert.Equal("PISO_NO_DISPONIBLE", r.CodigoError);
    }

    [Fact]
    public async Task DisponibilidadPiso_ErrorDeProgramacion_NoSeOculta()
    {
        var piso = Substitute.For<IPisoHospitalarioCliente>();
        piso.ObtenerDisponibilidadAsync(Arg.Any<CancellationToken>()).ThrowsAsync(new InvalidOperationException("bug"));

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new ConsultarDisponibilidadPisoHandler(piso).Handle(new ConsultarDisponibilidadPisoQuery(), CancellationToken.None));
    }

    [Fact]
    public async Task DisponibilidadPiso_CanceladoPorElUsuario_NoSeConvierteEnError()
    {
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();
        var piso = Substitute.For<IPisoHospitalarioCliente>();
        piso.ObtenerDisponibilidadAsync(Arg.Any<CancellationToken>()).ThrowsAsync(new TaskCanceledException());

        await Assert.ThrowsAsync<TaskCanceledException>(() =>
            new ConsultarDisponibilidadPisoHandler(piso).Handle(new ConsultarDisponibilidadPisoQuery(), cts.Token));
    }

    [Fact]
    public async Task ProcedimientosQuirofano_Responde()
    {
        var quirofano = Substitute.For<IQuirofanoCliente>();
        quirofano.ObtenerProcedimientosAsync(Arg.Any<CancellationToken>())
            .Returns([new ProcedimientoQuirurgicoDto("APEND-01", "Apendicectomía", "Cirugía general", 60)]);

        var r = await new ConsultarProcedimientosQuirofanoHandler(quirofano).Handle(new ConsultarProcedimientosQuirofanoQuery(), CancellationToken.None);

        Assert.Single(r.Valor!);
    }

    [Theory]
    [MemberData(nameof(FallosDeRed))]
    public async Task ProcedimientosQuirofano_ModuloCaido_DevuelveError(Exception fallo)
    {
        var quirofano = Substitute.For<IQuirofanoCliente>();
        quirofano.ObtenerProcedimientosAsync(Arg.Any<CancellationToken>()).ThrowsAsync(fallo);

        var r = await new ConsultarProcedimientosQuirofanoHandler(quirofano).Handle(new ConsultarProcedimientosQuirofanoQuery(), CancellationToken.None);

        Assert.False(r.Exito);
    }

    [Fact]
    public async Task ProcedimientosQuirofano_ErrorDeProgramacion_NoSeOculta()
    {
        var quirofano = Substitute.For<IQuirofanoCliente>();
        quirofano.ObtenerProcedimientosAsync(Arg.Any<CancellationToken>()).ThrowsAsync(new InvalidOperationException("bug"));

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new ConsultarProcedimientosQuirofanoHandler(quirofano).Handle(new ConsultarProcedimientosQuirofanoQuery(), CancellationToken.None));
    }

    // ---- Validadores de folio ----

    public static TheoryData<string, bool> Folios => new()
    {
        { "URG-20261212-00000001", true },
        { "", false },
        { "URG 1", false },
        { "{\"$ne\":null}", false },
        { new string('A', 51), false }
    };

    private static bool EsValido<T>(AbstractValidator<T> validador, T solicitud) => validador.Validate(solicitud).IsValid;

    [Theory]
    [MemberData(nameof(Folios))]
    public void ValidadoresDeFolioDeIngreso(string folio, bool valido)
    {
        Assert.Equal(valido, EsValido(new ConsultarHistorialAtencionValidator(), new ConsultarHistorialAtencionQuery(folio)));
        Assert.Equal(valido, EsValido(new ConsultarReporteAtencionValidator(), new ConsultarReporteAtencionQuery(folio)));
        Assert.Equal(valido, EsValido(new ReenviarReporteAtencionValidator(), new ReenviarReporteAtencionCommand(folio)));
    }

    [Theory]
    [InlineData("QX-SOL-2026-000045", true)]
    [InlineData("", false)]
    [InlineData("QX/1", false)]
    [InlineData("QX-SOL-2026-000045-DEMASIADO-LARGO", false)]
    public void ValidadoresDeFolioDeSolicitudExterna(string folio, bool valido)
    {
        Assert.Equal(valido, EsValido(new ConsultarSolicitudCirugiaValidator(), new ConsultarSolicitudCirugiaQuery(folio)));
        Assert.Equal(valido, EsValido(new ConsultarSolicitudPisoValidator(), new ConsultarSolicitudPisoQuery(folio)));
    }
}
