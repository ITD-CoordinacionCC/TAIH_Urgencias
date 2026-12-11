using System.Net;
using System.Text.Json;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Urgencias.Application.CasosUso.Egreso.ConsultarReporteAtencion;
using Urgencias.Application.CasosUso.Egreso.EgresarPaciente;
using Urgencias.Application.CasosUso.Egreso.ReenviarReporteAtencion;
using Urgencias.Application.Comun.Seguridad;
using Urgencias.Application.ModulosExternos;
using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Application.Repositorios;
using Urgencias.Domain.Entidades;
using Urgencias.Domain.Enums;
using Urgencias.Infrastructure.ModulosExternos.Http;
using Urgencias.Infrastructure.ModulosExternos.Simulados;
using Xunit;

namespace Urgencias.Tests.CasosUso;

/// <summary>Pruebas de CU26 (egreso) y CU29 (reporte de atención a Expediente), Persona C.</summary>
public sealed class EgresoYReporteAtencionTests
{
    private static readonly DateTimeOffset Base = new(2026, 12, 10, 20, 0, 0, TimeSpan.Zero);

    private readonly IIngresoUrgenciasRepositorio _repo = Substitute.For<IIngresoUrgenciasRepositorio>();
    private readonly IRegistroClinicoRepositorio _registro = Substitute.For<IRegistroClinicoRepositorio>();
    private readonly ICatalogoCie10Repositorio _catalogo = Substitute.For<ICatalogoCie10Repositorio>();
    private readonly IExpedienteReportesCliente _expediente = Substitute.For<IExpedienteReportesCliente>();
    private readonly IUsuarioActual _usuario = Substitute.For<IUsuarioActual>();

    public EgresoYReporteAtencionTests()
    {
        _usuario.UsuarioId.Returns("dev-medico");
        _usuario.Nombre.Returns("Dra. Prueba");
        _usuario.PersonalUuid.Returns(Guid.Parse("6f1d2c3b-0a4e-4b5f-8c6d-7e8f9a0b1c23"));
        _registro.RegistrarEgresoAsync(Arg.Any<Guid>(), Arg.Any<EgresoUrgencias>(), Arg.Any<CancellationToken>()).Returns(true);
        _registro.ActualizarEnvioReporteAsync(default, default!, default, default, default, default).ReturnsForAnyArgs(true);
        _catalogo.ObtenerPorCodigoAsync("I46.9", Arg.Any<CancellationToken>())
            .Returns(DiagnosticoCie10.Crear("I46.9", "Paro cardíaco, no especificado"));
        _expediente.EnviarReporteAtencionAsync(Arg.Any<ReporteAtencionUrgencias>(), Arg.Any<CancellationToken>())
            .Returns(new AcuseReporteExpediente("EXP-DOC-2026-000001", "RECIBIDO"));
    }

    private static IngresoUrgencias Ingreso(string folio, bool conDiagnostico = true, EstadoIngresoUrgencias estado = EstadoIngresoUrgencias.EnAtencion)
    {
        var ingreso = new IngresoUrgencias
        {
            Folio = folio,
            PacienteUuid = Guid.Parse("3f6c1a52-8d0e-4b7a-9c1d-2e5f7a8b9c01"),
            NombrePaciente = "Paciente Prueba",
            MotivoConsulta = "Fiebre y tos",
            HoraLlegadaUtc = Base,
            PrioridadActual = PrioridadTriage.Naranja,
            Estado = estado
        };

        ingreso.SignosVitales.Add(new RegistroSignosVitales
        {
            PresionSistolicaMmHg = 110, PresionDiastolicaMmHg = 70, FrecuenciaCardiacaLpm = 100, FrecuenciaRespiratoriaRpm = 22,
            TemperaturaCelsius = 38.2m, SaturacionOxigenoPorcentaje = 92, EscalaGlasgow = 15, EscalaDolorEva = 2,
            FechaRegistroUtc = Base.AddMinutes(5)
        });

        if (conDiagnostico)
        {
            ingreso.Diagnosticos.Add(new RegistroDiagnostico
            {
                CodigoCie10 = "J18.9", DescripcionCie10 = "Neumonía, no especificada", Tipo = TipoDiagnostico.Principal,
                Certeza = CertezaDiagnostico.Definitivo, FechaRegistroUtc = Base.AddMinutes(20)
            });
        }

        ingreso.Procedimientos.Add(new RegistroProcedimiento { Tipo = TipoProcedimiento.CanalizacionVenosa, FechaRegistroUtc = Base.AddMinutes(25) });
        return ingreso;
    }

    private EgresarPacienteHandler Handler() => new(_repo, _registro, _catalogo, _expediente, _usuario);

    private void ConIngreso(IngresoUrgencias i) => _repo.ObtenerPorFolioAsync(i.Folio, Arg.Any<CancellationToken>()).Returns(i);

    [Fact]
    public async Task AltaDomicilio_GuardaEgresoYMandaReporteConTodoLoRegistrado()
    {
        var ingreso = Ingreso("URG-20261210-70000001");
        ConIngreso(ingreso);

        var resultado = await Handler().Handle(
            new EgresarPacienteCommand(ingreso.Folio, TipoEgreso.AltaDomicilio, "Amoxicilina 500 mg c/8 h por 7 días"),
            CancellationToken.None);

        Assert.True(resultado.Exito);
        Assert.Equal(EgresoUrgencias.EnvioEnviado, resultado.Valor!.EstadoEnvioExpediente);
        Assert.Equal("EXP-DOC-2026-000001", resultado.Valor.FolioDocumentoExpediente);

        await _registro.Received(1).RegistrarEgresoAsync(ingreso.Id,
            Arg.Is<EgresoUrgencias>(e => e.Tipo == TipoEgreso.AltaDomicilio && e.MedicoNombre == "Dra. Prueba"),
            Arg.Any<CancellationToken>());
        await _expediente.Received(1).EnviarReporteAtencionAsync(
            Arg.Is<ReporteAtencionUrgencias>(r =>
                r.TipoEgreso == "ALTA_DOMICILIO" &&
                r.FolioReferencia == ingreso.Folio &&
                r.PrioridadTriage == "NARANJA" &&
                r.Diagnosticos.Count == 1 && r.Diagnosticos[0].Tipo == "PRINCIPAL" && r.Diagnosticos[0].Certeza == "DEFINITIVO" &&
                r.SignosVitales != null && r.SignosVitales.SaturacionOxigeno == 92 &&
                r.Procedimientos.Count == 1 && r.Procedimientos[0].Tipo == "CANALIZACION_VENOSA" &&
                r.Defuncion == null),
            Arg.Any<CancellationToken>());
        await _registro.Received(1).ActualizarEnvioReporteAsync(
            Arg.Is(ingreso.Id),
            Arg.Is(EgresoUrgencias.EnvioEnviado),
            Arg.Is<string?>("EXP-DOC-2026-000001"),
            Arg.Is<string?>(m => m == null),
            Arg.Any<DateTimeOffset>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Defuncion_MandaDatosExp8ConCausaDelCatalogo_AunSinValoracion()
    {
        var ingreso = Ingreso("URG-20261210-70000002", conDiagnostico: false, estado: EstadoIngresoUrgencias.EnEsperaDeAtencion);
        ConIngreso(ingreso);
        var hora = new DateTimeOffset(2026, 12, 10, 19, 45, 0, TimeSpan.FromHours(-6));

        var resultado = await Handler().Handle(
            new EgresarPacienteCommand(ingreso.Folio, TipoEgreso.Defuncion, FechaHoraDefuncion: hora, CausaDefuncionCie10: "I46.9", Observaciones: "Sin respuesta a RCP"),
            CancellationToken.None);

        Assert.True(resultado.Exito);
        await _expediente.Received(1).EnviarReporteAtencionAsync(
            Arg.Is<ReporteAtencionUrgencias>(r =>
                r.TipoEgreso == "DEFUNCION" &&
                r.Defuncion != null &&
                r.Defuncion.CausaDirectaCie10 == "I46.9" &&
                r.Defuncion.CausaDirectaDescripcion == "Paro cardíaco, no especificado" &&
                r.Defuncion.FechaHoraDefuncionUtc == hora.ToUniversalTime()),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Defuncion_CausaFueraDelCatalogo_SeRechazaSinEgresar()
    {
        var ingreso = Ingreso("URG-20261210-70000003");
        ConIngreso(ingreso);

        var resultado = await Handler().Handle(
            new EgresarPacienteCommand(ingreso.Folio, TipoEgreso.Defuncion, FechaHoraDefuncion: Base, CausaDefuncionCie10: "Z99.9"),
            CancellationToken.None);

        Assert.Equal("CIE10_NO_ENCONTRADO", resultado.CodigoError);
        await _registro.DidNotReceiveWithAnyArgs().RegistrarEgresoAsync(default, default!, default);
    }

    [Fact]
    public async Task Alta_SinDiagnosticoPrincipal_SeRechaza()
    {
        var ingreso = Ingreso("URG-20261210-70000004", conDiagnostico: false);
        ConIngreso(ingreso);

        var resultado = await Handler().Handle(new EgresarPacienteCommand(ingreso.Folio, TipoEgreso.AltaDomicilio, "Reposo"), CancellationToken.None);

        Assert.Equal("DIAGNOSTICO_REQUERIDO", resultado.CodigoError);
    }

    [Fact]
    public async Task TrasladoPiso_SinValoracion_SeRechaza()
    {
        var ingreso = Ingreso("URG-20261210-70000005", estado: EstadoIngresoUrgencias.EnEsperaDeAtencion);
        ConIngreso(ingreso);

        var resultado = await Handler().Handle(new EgresarPacienteCommand(ingreso.Folio, TipoEgreso.TrasladoPiso), CancellationToken.None);

        Assert.Equal("VALORACION_NO_INICIADA", resultado.CodigoError);
    }

    [Fact]
    public async Task AltaVoluntaria_SinValoracionNiDiagnostico_SePermite()
    {
        var ingreso = Ingreso("URG-20261210-70000006", conDiagnostico: false, estado: EstadoIngresoUrgencias.EnEsperaDeTriage);
        ConIngreso(ingreso);

        var resultado = await Handler().Handle(new EgresarPacienteCommand(ingreso.Folio, TipoEgreso.AltaVoluntaria), CancellationToken.None);

        Assert.True(resultado.Exito);
    }

    [Fact]
    public async Task FolioYaEgresado_SeRechaza()
    {
        var ingreso = Ingreso("URG-20261210-70000007", estado: EstadoIngresoUrgencias.Egresado);
        ConIngreso(ingreso);

        var resultado = await Handler().Handle(new EgresarPacienteCommand(ingreso.Folio, TipoEgreso.AltaVoluntaria), CancellationToken.None);

        Assert.Equal("INGRESO_NO_ACTIVO", resultado.CodigoError);
    }

    [Fact]
    public async Task OtroMedicoEgresoAlMismoTiempo_NoMandaReporteDuplicado()
    {
        var ingreso = Ingreso("URG-20261210-70000008");
        ConIngreso(ingreso);
        _registro.RegistrarEgresoAsync(Arg.Any<Guid>(), Arg.Any<EgresoUrgencias>(), Arg.Any<CancellationToken>()).Returns(false);

        var resultado = await Handler().Handle(new EgresarPacienteCommand(ingreso.Folio, TipoEgreso.AltaDomicilio, "Reposo"), CancellationToken.None);

        Assert.Equal("INGRESO_NO_ACTIVO", resultado.CodigoError);
        await _expediente.DidNotReceiveWithAnyArgs().EnviarReporteAtencionAsync(default!, default);
    }

    [Fact]
    public async Task ExpedienteNoResponde_ElEgresoSeGuardaYElReporteQuedaPendiente()
    {
        var ingreso = Ingreso("URG-20261210-70000009");
        ConIngreso(ingreso);
        _expediente.EnviarReporteAtencionAsync(Arg.Any<ReporteAtencionUrgencias>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new HttpRequestException("timeout", null, HttpStatusCode.ServiceUnavailable));

        var resultado = await Handler().Handle(new EgresarPacienteCommand(ingreso.Folio, TipoEgreso.AltaDomicilio, "Reposo"), CancellationToken.None);

        Assert.True(resultado.Exito);
        Assert.Equal(EgresoUrgencias.EnvioPendiente, resultado.Valor!.EstadoEnvioExpediente);
        await _registro.Received(1).ActualizarEnvioReporteAsync(
            Arg.Is(ingreso.Id),
            Arg.Is(EgresoUrgencias.EnvioPendiente),
            Arg.Is<string?>(f => f == null),
            Arg.Any<string?>(),
            Arg.Any<DateTimeOffset>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ExpedienteRechazaCon400_QuedaRechazadoConMotivo()
    {
        var ingreso = Ingreso("URG-20261210-70000010");
        ConIngreso(ingreso);
        _expediente.EnviarReporteAtencionAsync(Arg.Any<ReporteAtencionUrgencias>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new HttpRequestException("falta campo", null, HttpStatusCode.BadRequest));

        var resultado = await Handler().Handle(new EgresarPacienteCommand(ingreso.Folio, TipoEgreso.AltaDomicilio, "Reposo"), CancellationToken.None);

        Assert.Equal(EgresoUrgencias.EnvioRechazado, resultado.Valor!.EstadoEnvioExpediente);
        Assert.Equal("falta campo", resultado.Valor.AvisoExpediente);
    }

    [Fact]
    public void Validator_ReglasPorTipo()
    {
        var v = new EgresarPacienteValidator();

        Assert.False(v.Validate(new EgresarPacienteCommand("URG-1", TipoEgreso.AltaDomicilio)).IsValid);
        Assert.False(v.Validate(new EgresarPacienteCommand("URG-1", TipoEgreso.ReferenciaOtraUnidad)).IsValid);
        Assert.False(v.Validate(new EgresarPacienteCommand("URG-1", TipoEgreso.Defuncion, CausaDefuncionCie10: "I46.9")).IsValid);
        Assert.False(v.Validate(new EgresarPacienteCommand("URG-1", TipoEgreso.Defuncion, FechaHoraDefuncion: DateTimeOffset.UtcNow.AddHours(2), CausaDefuncionCie10: "I46.9")).IsValid);
        Assert.False(v.Validate(new EgresarPacienteCommand("URG-1", TipoEgreso.Defuncion, FechaHoraDefuncion: Base, CausaDefuncionCie10: "paro")).IsValid);
        Assert.True(v.Validate(new EgresarPacienteCommand("URG-1", TipoEgreso.Defuncion, FechaHoraDefuncion: Base, CausaDefuncionCie10: "I46.9")).IsValid);
        Assert.True(v.Validate(new EgresarPacienteCommand("URG-1", TipoEgreso.ReferenciaOtraUnidad, UnidadDestino: "HG Zona 1")).IsValid);
        Assert.True(v.Validate(new EgresarPacienteCommand("URG-1", TipoEgreso.AltaVoluntaria)).IsValid);
    }

    [Fact]
    public async Task Reenviar_Pendiente_UsaLaMismaClaveOrigen()
    {
        var ingreso = Ingreso("URG-20261210-70000011", estado: EstadoIngresoUrgencias.Egresado);
        ingreso.Egreso = new EgresoUrgencias { Tipo = TipoEgreso.AltaDomicilio, EstadoEnvioReporte = EgresoUrgencias.EnvioPendiente };
        ConIngreso(ingreso);

        var resultado = await new ReenviarReporteAtencionHandler(_repo, _registro, _expediente)
            .Handle(new ReenviarReporteAtencionCommand(ingreso.Folio), CancellationToken.None);

        Assert.True(resultado.Exito);
        Assert.Equal(EgresoUrgencias.EnvioEnviado, resultado.Valor!.EstadoEnvio);
        await _expediente.Received(1).EnviarReporteAtencionAsync(
            Arg.Is<ReporteAtencionUrgencias>(r => r.ClaveOrigen == ingreso.Egreso!.ClaveOrigenReporte), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Reenviar_YaEnviado_NoVuelveAMandar()
    {
        var ingreso = Ingreso("URG-20261210-70000012", estado: EstadoIngresoUrgencias.Egresado);
        ingreso.Egreso = new EgresoUrgencias { Tipo = TipoEgreso.AltaDomicilio, EstadoEnvioReporte = EgresoUrgencias.EnvioEnviado };
        ConIngreso(ingreso);

        var resultado = await new ReenviarReporteAtencionHandler(_repo, _registro, _expediente)
            .Handle(new ReenviarReporteAtencionCommand(ingreso.Folio), CancellationToken.None);

        Assert.Equal("REPORTE_YA_ENVIADO", resultado.CodigoError);
        await _expediente.DidNotReceiveWithAnyArgs().EnviarReporteAtencionAsync(default!, default);
    }

    [Fact]
    public async Task ConsultarReporte_NoEgresado_AvisaQueSeGeneraAlEgresar()
    {
        var ingreso = Ingreso("URG-20261210-70000013");
        _repo.ObtenerPorFolioLecturaAsync(ingreso.Folio, Arg.Any<CancellationToken>()).Returns(ingreso);

        var resultado = await new ConsultarReporteAtencionHandler(_repo)
            .Handle(new ConsultarReporteAtencionQuery(ingreso.Folio), CancellationToken.None);

        Assert.Equal("INGRESO_NO_EGRESADO", resultado.CodigoError);
    }

    [Fact]
    public async Task Simulado_ReenvioDevuelveMismoFolio()
    {
        var ingreso = Ingreso("URG-20261210-70000014", estado: EstadoIngresoUrgencias.Egresado);
        ingreso.Egreso = new EgresoUrgencias { Tipo = TipoEgreso.AltaDomicilio };
        var reporte = ReporteAtencionMapeo.Construir(ingreso);
        var simulado = new ExpedienteReportesClienteSimulado();

        var a = await simulado.EnviarReporteAtencionAsync(reporte);
        var b = await simulado.EnviarReporteAtencionAsync(reporte);

        Assert.Equal(a.FolioDocumento, b.FolioDocumento);
        Assert.StartsWith(ExpedienteReportesClienteSimulado.PrefijoFolio, a.FolioDocumento);
    }

    [Fact]
    public void PayloadHttp_FechasEnHoraLocalSinZonaYFormatoDelContrato()
    {
        var ingreso = Ingreso("URG-20261210-70000015", estado: EstadoIngresoUrgencias.Egresado);
        ingreso.Egreso = new EgresoUrgencias
        {
            Tipo = TipoEgreso.Defuncion,
            FechaEgresoUtc = new DateTimeOffset(2026, 12, 11, 2, 0, 0, TimeSpan.Zero),
            Defuncion = new DatosDefuncion
            {
                FechaHoraDefuncionUtc = new DateTimeOffset(2026, 12, 11, 1, 45, 0, TimeSpan.Zero),
                CausaDirectaCie10 = "I46.9",
                CausaDirectaDescripcion = "Paro cardíaco, no especificado"
            }
        };

        var json = JsonSerializer.Serialize(ExpedienteReportesClienteHttp.CrearPayload(ReporteAtencionMapeo.Construir(ingreso)));
        using var doc = JsonDocument.Parse(json);
        var a = doc.RootElement.GetProperty("data").GetProperty("attributes");

        Assert.Equal("reporteAtencionUrgencias", doc.RootElement.GetProperty("data").GetProperty("type").GetString());
        Assert.Equal("URG", a.GetProperty("moduloOrigen").GetString());
        Assert.Equal("2026-12-10T14:00:00", a.GetProperty("fechaIngreso").GetString());
        Assert.Equal("2026-12-10T20:00:00", a.GetProperty("fechaEgreso").GetString());
        Assert.Equal("DEFUNCION", a.GetProperty("tipoEgreso").GetString());
        Assert.Equal("2026-12-10T19:45:00", a.GetProperty("defuncion").GetProperty("fechaHoraDefuncion").GetString());
        Assert.Equal("I46.9", a.GetProperty("defuncion").GetProperty("causaDirecta").GetProperty("codigoCie10").GetString());
        Assert.Equal(JsonValueKind.Null, a.GetProperty("signosVitales").GetProperty("pesoKg").ValueKind);
    }
}
