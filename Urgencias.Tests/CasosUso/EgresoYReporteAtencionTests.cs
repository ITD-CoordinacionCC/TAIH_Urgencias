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
        _registro.ActualizarEnvioReporteAsync(Guid.Empty, default!, default, default, default, default).ReturnsForAnyArgs(true);
        _catalogo.ObtenerPorCodigoAsync("I46.9", Arg.Any<CancellationToken>())
            .Returns(DiagnosticoCie10.Crear("I46.9", "Paro cardíaco, no especificado"));
        _expediente.EnviarDocumentoClinicoAsync(Arg.Any<DocumentoClinicoExpediente>(), Arg.Any<CancellationToken>())
            .Returns(ci => new AcuseDocumentoExpediente(
                ci.Arg<DocumentoClinicoExpediente>().FolioReferencia, "DOC-" + ci.Arg<DocumentoClinicoExpediente>().FolioReferencia, "FIRMADO"));
        _expediente.RegistrarFallecimientoAsync(Arg.Any<FallecimientoExpediente>(), Arg.Any<CancellationToken>())
            .Returns(ci => new AcuseDocumentoExpediente(ci.Arg<FallecimientoExpediente>().FolioReferencia, "DOC-DEF", "FIRMADO"));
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
    public async Task AltaDomicilio_GuardaEgresoYMandaReporteREPConLoRegistrado()
    {
        var ingreso = Ingreso("URG-20261210-70000001");
        ConIngreso(ingreso);

        var resultado = await Handler().Handle(
            new EgresarPacienteCommand(ingreso.Folio, TipoEgreso.AltaDomicilio, "Amoxicilina 500 mg c/8 h por 7 días"),
            CancellationToken.None);

        Assert.True(resultado.Exito);
        Assert.Equal(EgresoUrgencias.EnvioEnviado, resultado.Valor!.EstadoEnvioExpediente);
        Assert.Equal("DOC-URG-20261210-70000001-REP", resultado.Valor.FolioDocumentoExpediente);

        await _registro.Received(1).RegistrarEgresoAsync(ingreso.Id,
            Arg.Is<EgresoUrgencias>(e => e.Tipo == TipoEgreso.AltaDomicilio && e.MedicoNombre == "Dra. Prueba"),
            Arg.Any<CancellationToken>());

        // Sin notas: solo se manda el reporte, firmado por el médico que egresa.
        await _expediente.Received(1).EnviarDocumentoClinicoAsync(Arg.Any<DocumentoClinicoExpediente>(), Arg.Any<CancellationToken>());
        await _expediente.Received(1).EnviarDocumentoClinicoAsync(
            Arg.Is<DocumentoClinicoExpediente>(d =>
                d.FolioReferencia == "URG-20261210-70000001-REP" &&
                d.TipoDocumento == "REPORTE_ATENCION_URGENCIAS" &&
                d.AutorPersonalUuid == Guid.Parse("6f1d2c3b-0a4e-4b5f-8c6d-7e8f9a0b1c23")),
            Arg.Any<CancellationToken>());
        await _expediente.DidNotReceiveWithAnyArgs().RegistrarFallecimientoAsync(default!, default);
        await _registro.Received(1).ActualizarEnvioReporteAsync(
            Arg.Is(ingreso.Id),
            Arg.Is(EgresoUrgencias.EnvioEnviado),
            Arg.Is<string?>("DOC-URG-20261210-70000001-REP"),
            Arg.Is<string?>(m => m == null),
            Arg.Any<DateTimeOffset>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Defuncion_MandaExp8AlFinalConCausaDelCatalogo_AunSinValoracion()
    {
        var ingreso = Ingreso("URG-20261210-70000002", conDiagnostico: false, estado: EstadoIngresoUrgencias.EnEsperaDeAtencion);
        ConIngreso(ingreso);
        var hora = new DateTimeOffset(2026, 12, 10, 19, 45, 0, TimeSpan.FromHours(-6));

        var resultado = await Handler().Handle(
            new EgresarPacienteCommand(ingreso.Folio, TipoEgreso.Defuncion, FechaHoraDefuncion: hora, CausaDefuncionCie10: "I46.9", Observaciones: "Sin respuesta a RCP"),
            CancellationToken.None);

        Assert.True(resultado.Exito);
        Received.InOrder(() =>
        {
            _expediente.EnviarDocumentoClinicoAsync(
                Arg.Is<DocumentoClinicoExpediente>(d => d.FolioReferencia == "URG-20261210-70000002-REP"), Arg.Any<CancellationToken>());
            _expediente.RegistrarFallecimientoAsync(
                Arg.Is<FallecimientoExpediente>(f =>
                    f.FolioReferencia == "URG-20261210-70000002-DEF" &&
                    f.CausaCie10 == "I46.9" &&
                    f.CausaDescripcion == "Paro cardíaco, no especificado" &&
                    f.FechaHoraFallecimientoUtc == hora.ToUniversalTime() &&
                    f.MedicoCertificaPersonalUuid == Guid.Parse("6f1d2c3b-0a4e-4b5f-8c6d-7e8f9a0b1c23")),
                Arg.Any<CancellationToken>());
        });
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
        await _registro.DidNotReceiveWithAnyArgs().RegistrarEgresoAsync(Guid.Empty, default!, default);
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
        await _expediente.DidNotReceiveWithAnyArgs().EnviarDocumentoClinicoAsync(default!, default);
    }

    [Fact]
    public async Task ExpedienteNoResponde_ElEgresoSeGuardaYElReporteQuedaPendiente()
    {
        var ingreso = Ingreso("URG-20261210-70000009");
        ConIngreso(ingreso);
        _expediente.EnviarDocumentoClinicoAsync(Arg.Any<DocumentoClinicoExpediente>(), Arg.Any<CancellationToken>())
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
        _expediente.EnviarDocumentoClinicoAsync(Arg.Any<DocumentoClinicoExpediente>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new HttpRequestException("falta campo", null, HttpStatusCode.BadRequest));

        var resultado = await Handler().Handle(new EgresarPacienteCommand(ingreso.Folio, TipoEgreso.AltaDomicilio, "Reposo"), CancellationToken.None);

        Assert.Equal(EgresoUrgencias.EnvioRechazado, resultado.Valor!.EstadoEnvioExpediente);
        Assert.Contains("falta campo", resultado.Valor.AvisoExpediente);
        Assert.Contains("-REP", resultado.Valor.AvisoExpediente);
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

        // Traslados: folio obligatorio y con prefijo según el destino (PH- para Piso, QX- para Quirófano).
        Assert.False(v.Validate(new EgresarPacienteCommand("URG-1", TipoEgreso.TrasladoPiso)).IsValid);
        Assert.False(v.Validate(new EgresarPacienteCommand("URG-1", TipoEgreso.TrasladoPiso, FolioDestino: "asd")).IsValid);
        Assert.False(v.Validate(new EgresarPacienteCommand("URG-1", TipoEgreso.TrasladoPiso, FolioDestino: "QX-SOL-2026-000001")).IsValid);
        Assert.True(v.Validate(new EgresarPacienteCommand("URG-1", TipoEgreso.TrasladoPiso, FolioDestino: "PH-RC-2026-000001")).IsValid);

        Assert.False(v.Validate(new EgresarPacienteCommand("URG-1", TipoEgreso.TrasladoQuirofano)).IsValid);
        Assert.False(v.Validate(new EgresarPacienteCommand("URG-1", TipoEgreso.TrasladoQuirofano, FolioDestino: "PH-RC-2026-000001")).IsValid);
        Assert.True(v.Validate(new EgresarPacienteCommand("URG-1", TipoEgreso.TrasladoQuirofano, FolioDestino: "QX-SOL-2026-000001")).IsValid);
    }

    [Fact]
    public async Task Reenviar_Pendiente_RepiteLosMismosFolios()
    {
        var ingreso = Ingreso("URG-20261210-70000011", estado: EstadoIngresoUrgencias.Egresado);
        ingreso.Egreso = new EgresoUrgencias { Tipo = TipoEgreso.AltaDomicilio, EstadoEnvioReporte = EgresoUrgencias.EnvioPendiente };
        ConIngreso(ingreso);

        var resultado = await new ReenviarReporteAtencionHandler(_repo, _registro, _expediente)
            .Handle(new ReenviarReporteAtencionCommand(ingreso.Folio), CancellationToken.None);

        Assert.True(resultado.Exito);
        Assert.Equal(EgresoUrgencias.EnvioEnviado, resultado.Valor!.EstadoEnvio);
        await _expediente.Received(1).EnviarDocumentoClinicoAsync(
            Arg.Is<DocumentoClinicoExpediente>(d => d.FolioReferencia == "URG-20261210-70000011-REP"), Arg.Any<CancellationToken>());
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
        await _expediente.DidNotReceiveWithAnyArgs().EnviarDocumentoClinicoAsync(default!, default);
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
    public async Task Simulado_MismoFolioReferenciaDevuelveMismoFolioDocumento()
    {
        var ingreso = Ingreso("URG-20261210-70000014", estado: EstadoIngresoUrgencias.Egresado);
        ingreso.Egreso = new EgresoUrgencias { Tipo = TipoEgreso.AltaDomicilio };
        var reporte = PaqueteExpedienteMapeo.Construir(ingreso).Documentos[^1];
        var simulado = new ExpedienteReportesClienteSimulado();

        var a = await simulado.EnviarDocumentoClinicoAsync(reporte);
        var b = await simulado.EnviarDocumentoClinicoAsync(reporte);

        Assert.Equal(a.FolioDocumento, b.FolioDocumento);
        Assert.Equal("FIRMADO", a.Estado);
        Assert.True(a.FolioDocumento!.Length <= 30);
    }

    [Fact]
    public void Paquete_ConNotas_SeparaNIyEVyElReporteSoloLlevaSusFolios()
    {
        var ingreso = Ingreso("URG-20261210-70000016", estado: EstadoIngresoUrgencias.Egresado);
        ingreso.NotaInicial = new NotaInicialUrgencias
        {
            ResumenInterrogatorio = "Tos de 3 días", ExploracionFisica = "Estertores", PlanTratamiento = "Antibiótico",
            Pronostico = "Reservado", PersonalUuid = Guid.Parse("11111111-aaaa-4aaa-8aaa-111111111111"), FechaRegistroUtc = Base.AddMinutes(30)
        };
        ingreso.NotasEvolucion.Add(new NotaEvolucion { Evolucion = "Segunda", PlanTratamiento = "x", Pronostico = "y", FechaRegistroUtc = Base.AddMinutes(120) });
        ingreso.NotasEvolucion.Add(new NotaEvolucion { Evolucion = "Primera", PlanTratamiento = "x", Pronostico = "y", FechaRegistroUtc = Base.AddMinutes(60) });
        ingreso.Egreso = new EgresoUrgencias { Tipo = TipoEgreso.TrasladoPiso, FolioDestino = "PH-RC-2026-000001" };

        var paquete = PaqueteExpedienteMapeo.Construir(ingreso);

        Assert.Equal(
            new[] { "URG-20261210-70000016-NI", "URG-20261210-70000016-EV01", "URG-20261210-70000016-EV02", "URG-20261210-70000016-REP" },
            paquete.Documentos.Select(d => d.FolioReferencia).ToArray());
        Assert.Equal("CONSULTA", paquete.Documentos[0].TipoNota);
        var payloadNota = JsonSerializer.Serialize(ExpedienteReportesClienteHttp.CrearPayloadDocumento(paquete.Documentos[0]));
        Assert.Contains("\"tipoDocumento\":\"NOTA_MEDICA\",\"tipoNota\":\"CONSULTA\"", payloadNota);
        Assert.Null(paquete.Documentos[3].TipoNota);
        Assert.Equal(Guid.Parse("11111111-aaaa-4aaa-8aaa-111111111111"), paquete.Documentos[0].AutorPersonalUuid);
        Assert.Equal("EVOLUCION", paquete.Documentos[1].TipoNota);
        Assert.Null(paquete.Fallecimiento);

        var contenidoEv01 = JsonSerializer.Serialize(paquete.Documentos[1].Contenido);
        Assert.Contains("Primera", contenidoEv01);

        var reporte = JsonSerializer.Serialize(paquete.Documentos[3].Contenido);
        Assert.Contains("\"folioNotaInicial\":\"URG-20261210-70000016-NI\"", reporte);
        Assert.Contains("URG-20261210-70000016-EV02", reporte);
        Assert.Contains("\"tipoEgreso\":\"TRASLADO_PISO\"", reporte);
        Assert.DoesNotContain("Estertores", reporte);
        Assert.DoesNotContain("Primera", reporte);
    }

    [Fact]
    public void PayloadHttp_DocumentoConCamposAfueraYContenidoDentro_SinClaveOrigen()
    {
        var ingreso = Ingreso("URG-20261210-70000015", estado: EstadoIngresoUrgencias.Egresado);
        ingreso.Egreso = new EgresoUrgencias
        {
            Tipo = TipoEgreso.AltaDomicilio,
            IndicacionesEgreso = "Reposo",
            PersonalUuid = Guid.Parse("6f1d2c3b-0a4e-4b5f-8c6d-7e8f9a0b1c23"),
            FechaEgresoUtc = new DateTimeOffset(2026, 12, 11, 2, 0, 0, TimeSpan.Zero)
        };

        var documento = PaqueteExpedienteMapeo.Construir(ingreso).Documentos[^1];
        var json = JsonSerializer.Serialize(ExpedienteReportesClienteHttp.CrearPayloadDocumento(documento));
        using var doc = JsonDocument.Parse(json);
        var data = doc.RootElement.GetProperty("data");
        var a = data.GetProperty("attributes");

        Assert.Equal("documentoClinico", data.GetProperty("type").GetString());
        Assert.Equal("URG", a.GetProperty("moduloOrigen").GetString());
        Assert.Equal("URG-20261210-70000015-REP", a.GetProperty("folioReferencia").GetString());
        Assert.Equal("REPORTE_ATENCION_URGENCIAS", a.GetProperty("tipoDocumento").GetString());
        Assert.Equal("6f1d2c3b-0a4e-4b5f-8c6d-7e8f9a0b1c23", a.GetProperty("autorPersonalUuid").GetString());
        Assert.Equal("2026-12-10T20:00:00", a.GetProperty("fechaHora").GetString());
        Assert.False(a.TryGetProperty("claveOrigen", out _));
        Assert.Equal(JsonValueKind.Null, a.GetProperty("tipoNota").ValueKind);

        var c = a.GetProperty("contenido");
        Assert.Equal("2026-12-10T14:00:00", c.GetProperty("fechaIngreso").GetString());
        Assert.Equal("NARANJA", c.GetProperty("prioridadTriage").GetString());
        Assert.Equal("ALTA_DOMICILIO", c.GetProperty("tipoEgreso").GetString());
        Assert.Equal("J18.9", c.GetProperty("diagnosticos")[0].GetProperty("codigoCie10").GetString());
        Assert.Equal(92, c.GetProperty("signosVitales").GetProperty("saturacionOxigeno").GetInt32());
        Assert.False(c.GetProperty("signosVitales").TryGetProperty("pesoKg", out _));
        Assert.Equal("CANALIZACION_VENOSA", c.GetProperty("procedimientos")[0].GetProperty("tipo").GetString());
    }

    [Fact]
    public void PayloadHttp_FallecimientoConLosNombresDeExpediente()
    {
        var fallecimiento = new FallecimientoExpediente(
            "URG-20261210-70000017-DEF",
            Guid.Parse("3f6c1a52-8d0e-4b7a-9c1d-2e5f7a8b9c01"),
            new DateTimeOffset(2026, 12, 11, 1, 45, 0, TimeSpan.Zero),
            "I46.9",
            "Paro cardíaco, no especificado",
            Guid.Parse("6f1d2c3b-0a4e-4b5f-8c6d-7e8f9a0b1c23"),
            "Sin respuesta a RCP");

        var json = JsonSerializer.Serialize(ExpedienteReportesClienteHttp.CrearPayloadFallecimiento(fallecimiento));
        using var doc = JsonDocument.Parse(json);
        var a = doc.RootElement.GetProperty("data").GetProperty("attributes");

        Assert.Equal("URG-20261210-70000017-DEF", a.GetProperty("folioReferencia").GetString());
        Assert.Equal("2026-12-10T19:45:00", a.GetProperty("fechaHoraFallecimiento").GetString());
        Assert.Equal("I46.9", a.GetProperty("causaCie10").GetString());
        Assert.Equal("6f1d2c3b-0a4e-4b5f-8c6d-7e8f9a0b1c23", a.GetProperty("medicoCertificaPersonalUuid").GetString());
        Assert.False(a.TryGetProperty("fechaHoraDefuncion", out _));
        Assert.False(a.TryGetProperty("medicoCertificaUuid", out _));
    }

    [Fact]
    public async Task TrasladoPiso_SinTrasladoSolicitado_SeRechaza()
    {
        var ingreso = Ingreso("URG-20261214-70000020");
        ConIngreso(ingreso);

        var resultado = await Handler().Handle(
            new EgresarPacienteCommand(ingreso.Folio, TipoEgreso.TrasladoPiso, FolioDestino: "PH-RC-2026-000001"),
            CancellationToken.None);

        Assert.False(resultado.Exito);
        Assert.Equal("TRASLADO_NO_SOLICITADO", resultado.CodigoError);
    }

    [Theory]
    [InlineData(TipoEgreso.TrasladoPiso, DepartamentoExterno.Quirofano, "QX-SOL-2026-000001", "PH-RC-2026-000001")]
    [InlineData(TipoEgreso.TrasladoQuirofano, DepartamentoExterno.PisoHospitalario, null, "QX-SOL-2026-000001")]
    public async Task Traslado_DestinoDistintoAlSolicitado_SeRechaza(
        TipoEgreso tipoEgreso,
        DepartamentoExterno destinoRegistrado,
        string? folioRegistrado,
        string folioEnviado)
    {
        var ingreso = Ingreso("URG-20261214-70000021");
        ingreso.TrasladoSolicitado = new SolicitudTrasladoUrgencias
        {
            Destino = destinoRegistrado,
            FolioSolicitudExterna = folioRegistrado,
            Estado = folioRegistrado is null ? "PENDIENTE_ENVIO" : "SOLICITADA",
            Pendiente = folioRegistrado is null
        };
        ConIngreso(ingreso);

        var resultado = await Handler().Handle(
            new EgresarPacienteCommand(ingreso.Folio, tipoEgreso, FolioDestino: folioEnviado),
            CancellationToken.None);

        Assert.False(resultado.Exito);
        Assert.Equal("DESTINO_TRASLADO_NO_COINCIDE", resultado.CodigoError);
    }

    [Fact]
    public async Task TrasladoQuirofano_FolioNoCoincideConElRegistrado_SeRechaza()
    {
        var ingreso = Ingreso("URG-20261214-70000022");
        ingreso.TrasladoSolicitado = new SolicitudTrasladoUrgencias
        {
            Destino = DepartamentoExterno.Quirofano,
            FolioSolicitudExterna = "QX-SOL-2026-000001",
            Estado = "SOLICITADA"
        };
        ConIngreso(ingreso);

        var resultado = await Handler().Handle(
            new EgresarPacienteCommand(ingreso.Folio, TipoEgreso.TrasladoQuirofano, FolioDestino: "QX-SOL-2026-999999"),
            CancellationToken.None);

        Assert.False(resultado.Exito);
        Assert.Equal("FOLIO_DESTINO_NO_COINCIDE", resultado.CodigoError);
        Assert.Contains("QX-SOL-2026-000001", resultado.MensajeError);
    }

    [Theory]
    [InlineData(TipoEgreso.TrasladoQuirofano, DepartamentoExterno.Quirofano, "QX-SOL-2026-000001", "qx-sol-2026-000001", "QX-SOL-2026-000001")]
    [InlineData(TipoEgreso.TrasladoPiso, DepartamentoExterno.PisoHospitalario, "PH-RC-2026-000005", "PH-RC-2026-000005", "PH-RC-2026-000005")]
    [InlineData(TipoEgreso.TrasladoPiso, DepartamentoExterno.PisoHospitalario, null, "PH-RC-2026-000006", "PH-RC-2026-000006")]
    public async Task Traslado_ConDestinoYFolioValidos_EgresaYGuardaFolioDestino(
        TipoEgreso tipoEgreso,
        DepartamentoExterno destino,
        string? folioRegistrado,
        string folioEnviado,
        string folioEsperado)
    {
        var ingreso = Ingreso("URG-20261214-70000023");
        ingreso.TrasladoSolicitado = new SolicitudTrasladoUrgencias
        {
            Destino = destino,
            FolioSolicitudExterna = folioRegistrado,
            Estado = folioRegistrado is null ? "PENDIENTE_ENVIO" : "SOLICITADA",
            Pendiente = folioRegistrado is null
        };
        ConIngreso(ingreso);

        var resultado = await Handler().Handle(
            new EgresarPacienteCommand(ingreso.Folio, tipoEgreso, FolioDestino: folioEnviado),
            CancellationToken.None);

        Assert.True(resultado.Exito);
        Assert.Equal(folioEsperado, ingreso.Egreso!.FolioDestino);
    }
}
