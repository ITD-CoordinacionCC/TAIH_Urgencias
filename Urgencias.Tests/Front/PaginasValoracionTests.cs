using MediatR;
using NSubstitute;
using Urgencias.Application.CasosUso.Atencion.RegistrarNotaEvolucion;
using Urgencias.Application.CasosUso.Imagenologia.ConsultarEstudioImagen;
using Urgencias.Application.CasosUso.Imagenologia.SolicitarEstudioImagen;
using Urgencias.Application.CasosUso.Medicamentos.PrescribirMedicamento;
using Urgencias.Application.CasosUso.Medicamentos.ValidarAlergias;
using Urgencias.Application.CasosUso.Procedimientos.RegistrarConsentimientoInformado;
using Urgencias.Application.CasosUso.Sangre.ActualizarSolicitudSangre;
using Urgencias.Application.CasosUso.Sangre.ConsultarDisponibilidadSangre;
using Urgencias.Application.CasosUso.Sangre.SolicitarAdicionalesSangre;
using Urgencias.Application.CasosUso.Sangre.SolicitarSangreEstabilizacion;
using Urgencias.Application.CasosUso.Traslado.ConsultarProcedimientosQuirofano;
using Urgencias.Application.CasosUso.Valoracion.BuscarDiagnosticosCie10;
using Urgencias.Application.CasosUso.Valoracion.IniciarValoracionMedica;
using Urgencias.Application.CasosUso.Valoracion.RegistrarDiagnostico;
using Urgencias.Application.CasosUso.Valoracion.RegistrarNotaInicial;
using Urgencias.Application.Comun;
using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Domain.Constantes;
using Urgencias.Domain.Enums;
using Urgencias.Web.Pages.Valoracion;
using Xunit;
using static Urgencias.Tests.Front.PaginaPruebas;

namespace Urgencias.Tests.Front;

/// <summary>PageModels de Valoración (médico): Atender, Notas, Medicamentos, Sangre, Consentimiento e Imagenología.</summary>
public sealed class PaginasValoracionTests
{
    // ---- Medicamentos (CU18 / CU19) ----

    [Fact]
    public void Medicamentos_OnGetYNombreDe_RecortaFolioYResuelveCuadroBasico()
    {
        var pagina = Preparar(new MedicamentosModel(Substitute.For<ISender>()) { Folio = $" {Folio} " }, RolesUrgencias.Medico);

        pagina.OnGet();

        Assert.Equal(Folio, pagina.Folio);
        Assert.Contains("Paracetamol", MedicamentosModel.NombreDe("010000010400"));
        Assert.Null(MedicamentosModel.NombreDe("NO-EXISTE"));
    }

    [Fact]
    public async Task Medicamentos_OnPostAlergias_SinClaves_AvisaYCompletaFilas()
    {
        var sender = Substitute.For<ISender>();
        var pagina = Preparar(new MedicamentosModel(sender) { Folio = Folio, Partidas = [] }, RolesUrgencias.Medico);

        await pagina.OnPostAlergiasAsync(CancellationToken.None);

        Assert.False(pagina.ModelState.IsValid);
        Assert.Contains("Elige al menos un medicamento", Errores(pagina));
        Assert.Equal(MedicamentosModel.PartidasEnPantalla, pagina.Partidas.Count);
        await NoSeEnvio<ValidarAlergiasResponse>(sender);
    }

    [Fact]
    public async Task Medicamentos_OnPostAlergias_ConsultaPorNombreYOmiteFallos()
    {
        var ok = new ValidarAlergiasResponse(Folio, "Paracetamol 500 mg, tableta", true, ["Penicilina"], [], null);
        var sender = Substitute.For<ISender>();
        sender.Send(Arg.Is<IRequest<Resultado<ValidarAlergiasResponse>>>(r => EsConsultaAlergia(r, "Paracetamol")), Arg.Any<CancellationToken>())
            .Returns(Resultado<ValidarAlergiasResponse>.Ok(ok));
        sender.Send(Arg.Is<IRequest<Resultado<ValidarAlergiasResponse>>>(r => EsConsultaAlergia(r, "CLAVE-EXT")), Arg.Any<CancellationToken>())
            .Returns(Fallo<ValidarAlergiasResponse>("EXPEDIENTE_CAIDO"));

        var pagina = Preparar(new MedicamentosModel(sender)
        {
            Folio = $" {Folio} ",
            Partidas =
            [
                new MedicamentosModel.PartidaFormulario { Clave = "010000010400" },
                new MedicamentosModel.PartidaFormulario { Clave = "CLAVE-EXT" }
            ]
        }, RolesUrgencias.Medico);

        await pagina.OnPostAlergiasAsync(CancellationToken.None);

        Assert.Single(pagina.RevisionAlergias);
        Assert.Same(ok, pagina.RevisionAlergias[0]);
        Assert.Equal(MedicamentosModel.PartidasEnPantalla, pagina.Partidas.Count);
    }

    [Fact]
    public async Task Medicamentos_OnPostPrescribir_AlergiaDetectada_PideConfirmacionSinError()
    {
        var sender = Substitute.For<ISender>()
            .Responde(Resultado<PrescribirMedicamentoResponse>.Fallo("ALERGIA_DETECTADA", "Paciente alérgico a penicilina."));
        var pagina = Preparar(new MedicamentosModel(sender)
        {
            Folio = Folio,
            Indicaciones = "  Tomar con agua  ",
            Partidas = [new MedicamentosModel.PartidaFormulario { Clave = " SIM-MED-006 ", Dosis = " 800000 UI ", Frecuencia = " cada 12h ", Cantidad = 2 }]
        }, RolesUrgencias.Medico);

        await pagina.OnPostPrescribirAsync(CancellationToken.None);

        Assert.True(pagina.ModelState.IsValid);
        Assert.True(pagina.RequiereConfirmarAlergia);
        Assert.Contains("alérgico", pagina.MensajeAlergia);
        Assert.Null(pagina.Receta);
        await SeEnvioUnaVez<PrescribirMedicamentoCommand, PrescribirMedicamentoResponse>(sender, c =>
            c.Folio == Folio && c.Indicaciones == "Tomar con agua" && c.Partidas.Count == 1 && c.Partidas[0].ClaveCuadroBasico == "SIM-MED-006");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Medicamentos_OnPostPrescribir_Exito_PendienteConservaBorradorYEnviadaLimpia(bool pendienteEnvio)
    {
        var recetaId = Guid.NewGuid();
        var respuesta = new PrescribirMedicamentoResponse(
            recetaId, Folio, pendienteEnvio ? null : "FAR-001", pendienteEnvio ? "PENDIENTE" : "ACEPTADA",
            pendienteEnvio, [], true, [], []);
        var sender = Substitute.For<ISender>().Responde(Resultado<PrescribirMedicamentoResponse>.Ok(respuesta));
        var pagina = Preparar(new MedicamentosModel(sender)
        {
            Folio = Folio,
            Indicaciones = "Control dolor",
            ConfirmarPeseAAlergia = true,
            JustificacionAlergia = " Beneficio supera riesgo ",
            Partidas = [new MedicamentosModel.PartidaFormulario { Clave = "SIM-MED-001", Dosis = "500 mg", Frecuencia = "cada 8h", Cantidad = 3 }]
        }, RolesUrgencias.Medico);

        await pagina.OnPostPrescribirAsync(CancellationToken.None);

        Assert.Same(respuesta, pagina.Receta);
        if (pendienteEnvio)
        {
            Assert.Equal(recetaId, pagina.BorradorId);
            Assert.Equal("Control dolor", pagina.Indicaciones);
        }
        else
        {
            Assert.Null(pagina.BorradorId);
            Assert.Null(pagina.Indicaciones);
            Assert.False(pagina.ConfirmarPeseAAlergia);
            Assert.Null(pagina.JustificacionAlergia);
            Assert.All(pagina.Partidas, p => Assert.Null(p.Clave));
        }
    }

    [Fact]
    public async Task Medicamentos_OnPostPrescribir_FalloGenerico_DejaErrorYNoLimpia()
    {
        var sender = Substitute.For<ISender>().Responde(Fallo<PrescribirMedicamentoResponse>("PARTIDAS_VACIAS"));
        var pagina = Preparar(new MedicamentosModel(sender) { Folio = null, Indicaciones = "  " }, RolesUrgencias.Medico);

        await pagina.OnPostPrescribirAsync(CancellationToken.None);

        Assert.False(pagina.ModelState.IsValid);
        Assert.Null(pagina.Receta);
        Assert.False(pagina.RequiereConfirmarAlergia);
    }

    // ---- Notas médicas (CU12 / CU27) ----

    [Fact]
    public void Notas_OnGet_RecortaFolio()
    {
        var pagina = Preparar(new NotasModel(Substitute.For<ISender>()) { Folio = $" {Folio} " }, RolesUrgencias.Medico);
        pagina.OnGet();
        Assert.Equal(Folio, pagina.Folio);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Notas_OnPostInicial_ExitoLimpia_FalloConserva(bool exito)
    {
        var respuesta = new RegistrarNotaInicialResponse(Guid.NewGuid(), Folio, "Dolor torácico", ["I21.9"], true, DateTimeOffset.UtcNow);
        var sender = Substitute.For<ISender>().Responde(exito ? Resultado<RegistrarNotaInicialResponse>.Ok(respuesta) : Fallo<RegistrarNotaInicialResponse>());
        var pagina = Preparar(new NotasModel(sender) { Folio = $" {Folio} " }, RolesUrgencias.Medico);
        pagina.Inicial.ResumenInterrogatorio = " Dolor opresivo ";
        pagina.Inicial.ExploracionFisica = " Taquicardia ";
        pagina.Inicial.PlanTratamiento = " Monitoreo ";
        pagina.Inicial.Pronostico = " Reservado ";
        pagina.Inicial.EstadoMental = "   ";
        pagina.Inicial.ResultadosEstudios = " ECG normal ";

        await pagina.OnPostInicialAsync(CancellationToken.None);

        Assert.Equal(exito, pagina.NotaInicialRegistrada is not null);
        Assert.Equal(exito ? null : " Dolor opresivo ", pagina.Inicial.ResumenInterrogatorio);
        await SeEnvioUnaVez<RegistrarNotaInicialCommand, RegistrarNotaInicialResponse>(sender, c =>
            c.Folio == Folio && c.EstadoMental == null && c.ResultadosEstudios == "ECG normal");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Notas_OnPostEvolucion_ExitoLimpia_FalloConserva(bool exito)
    {
        var respuesta = new RegistrarNotaEvolucionResponse(Guid.NewGuid(), Folio, 2, ["I21.9"], true, DateTimeOffset.UtcNow);
        var sender = Substitute.For<ISender>().Responde(exito ? Resultado<RegistrarNotaEvolucionResponse>.Ok(respuesta) : Fallo<RegistrarNotaEvolucionResponse>());
        var pagina = Preparar(new NotasModel(sender) { Folio = Folio }, RolesUrgencias.Medico);
        pagina.Evolucion.Evolucion = " Estable ";
        pagina.Evolucion.PlanTratamiento = " Continuar vigilancia ";
        pagina.Evolucion.Pronostico = " Favorable ";
        pagina.Evolucion.ResultadosEstudios = "   ";

        await pagina.OnPostEvolucionAsync(CancellationToken.None);

        Assert.Equal(exito, pagina.EvolucionRegistrada is not null);
        Assert.Equal(exito ? null : " Estable ", pagina.Evolucion.Evolucion);
        await SeEnvioUnaVez<RegistrarNotaEvolucionCommand, RegistrarNotaEvolucionResponse>(sender, c =>
            c.Evolucion == "Estable" && c.ResultadosEstudios == null);
    }

    // ---- Banco de Sangre (CU15) ----

    private static SolicitudSangreResponse SolicitudSangre(string? folioBanco) => new(
        Folio, Guid.NewGuid(), folioBanco, "Eritrocitos", 2, 0, 2, "SOLICITADA", folioBanco is null, []);

    [Fact]
    public void Sangre_OnGet_RecortaFolio()
    {
        var pagina = Preparar(new SangreModel(Substitute.For<ISender>()) { Folio = $" {Folio} " }, RolesUrgencias.Medico);
        pagina.OnGet();
        Assert.Equal(Folio, pagina.Folio);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Sangre_OnPostDisponibilidad_MuestraResultadoOSilenciaEnFallo(bool exito)
    {
        var disp = new DisponibilidadSangreResponse(Folio, "Eritrocitos", GrupoSanguineo.O, FactorRh.Positivo, true);
        var sender = Substitute.For<ISender>().Responde(exito ? Resultado<DisponibilidadSangreResponse>.Ok(disp) : Fallo<DisponibilidadSangreResponse>());
        var pagina = Preparar(new SangreModel(sender) { Folio = Folio, Componente = ComponenteSanguineo.Plaquetas }, RolesUrgencias.Medico);

        await pagina.OnPostDisponibilidadAsync(CancellationToken.None);

        Assert.Equal(exito, pagina.Disponibilidad is not null);
        await SeEnvioUnaVez<ConsultarDisponibilidadSangreQuery, DisponibilidadSangreResponse>(sender, q =>
            q.Folio == Folio && q.Componente == ComponenteSanguineo.Plaquetas);
    }

    [Theory]
    [InlineData(true, "BS-2026-001")]
    [InlineData(true, null)]
    [InlineData(false, null)]
    public async Task Sangre_OnPostSolicitar_GuardaFolioDeBancoCuandoExiste(bool exito, string? folioBanco)
    {
        var resp = SolicitudSangre(folioBanco);
        var sender = Substitute.For<ISender>().Responde(exito ? Resultado<SolicitudSangreResponse>.Ok(resp) : Fallo<SolicitudSangreResponse>());
        var pagina = Preparar(new SangreModel(sender)
        {
            Folio = Folio,
            Componente = ComponenteSanguineo.PlasmaFrescoCongelado,
            Cantidad = 2,
            Prioridad = PrioridadSangre.Normal,
            FolioBancoSangre = "PREVIO"
        }, RolesUrgencias.Medico);

        await pagina.OnPostSolicitarAsync(CancellationToken.None);

        Assert.Equal(exito, pagina.Solicitud is not null);
        var esperado = exito && folioBanco is not null ? folioBanco : "PREVIO";
        Assert.Equal(esperado, pagina.FolioBancoSangre);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Sangre_OnPostAdicionalesYEstado_EnviaFolioRecortado(bool exito)
    {
        var resp = SolicitudSangre("BS-2026-009");
        var sender = Substitute.For<ISender>().Responde(exito ? Resultado<SolicitudSangreResponse>.Ok(resp) : Fallo<SolicitudSangreResponse>());
        var pagina = Preparar(new SangreModel(sender) { Folio = Folio, FolioBancoSangre = " BS-2026-009 ", Cantidad = 1 }, RolesUrgencias.Medico);

        await pagina.OnPostAdicionalesAsync(CancellationToken.None);
        Assert.Equal(exito, pagina.Solicitud is not null);

        await pagina.OnPostEstadoAsync(CancellationToken.None);
        Assert.Equal(exito, pagina.Solicitud is not null);

        await SeEnvioUnaVez<SolicitarAdicionalesSangreCommand, SolicitudSangreResponse>(sender, c => c.FolioBancoSangre == "BS-2026-009");
        await SeEnvioUnaVez<ActualizarSolicitudSangreCommand, SolicitudSangreResponse>(sender, c => c.FolioBancoSangre == "BS-2026-009");
    }

    // ---- Atender / Valoración inicial y CIE-10 (CU11 / CU13) ----

    [Fact]
    public async Task Atender_OnGet_SinBuscarNoConsultaYConBuscarCargaResultados()
    {
        var lista = (IReadOnlyList<DiagnosticoCie10Dto>)[new DiagnosticoCie10Dto("I21.9", "Infarto agudo del miocardio")];
        var sender = Substitute.For<ISender>().Responde(Resultado<IReadOnlyList<DiagnosticoCie10Dto>>.Ok(lista));

        var sinBuscar = Preparar(new AtenderModel(sender) { Folio = $" {Folio} ", Codigo = " i21.9 " }, RolesUrgencias.Medico);
        await sinBuscar.OnGetAsync(CancellationToken.None);
        Assert.Equal(Folio, sinBuscar.Folio);
        Assert.Equal("I21.9", sinBuscar.Codigo);
        await NoSeEnvio<IReadOnlyList<DiagnosticoCie10Dto>>(sender);

        var conBuscar = Preparar(new AtenderModel(sender) { Folio = Folio, Buscar = " infarto " }, RolesUrgencias.Medico);
        await conBuscar.OnGetAsync(CancellationToken.None);
        Assert.Single(conBuscar.Resultados);
    }

    [Fact]
    public async Task Atender_OnPostIniciar_CubreExitoYaIniciadaYFallo()
    {
        var resp = new IniciarValoracionMedicaResponse(
            Folio, EstadoIngresoUrgencias.EnAtencion, "Dra. Pérez", DateTimeOffset.UtcNow, true, ["Penicilina"], ["HTA"], GrupoSanguineo.A, FactorRh.Positivo);

        var pOk = Preparar(new AtenderModel(Substitute.For<ISender>().Responde(Resultado<IniciarValoracionMedicaResponse>.Ok(resp))) { Folio = Folio }, RolesUrgencias.Medico);
        await pOk.OnPostIniciarAsync(CancellationToken.None);
        Assert.Same(resp, pOk.Valoracion);

        var pYa = Preparar(new AtenderModel(Substitute.For<ISender>().Responde(
            Resultado<IniciarValoracionMedicaResponse>.Fallo("VALORACION_YA_INICIADA", "Ya iniciada."))) { Folio = Folio }, RolesUrgencias.Medico);
        await pYa.OnPostIniciarAsync(CancellationToken.None);
        Assert.True(pYa.ModelState.IsValid);
        Assert.Equal("Ya iniciada.", pYa.Aviso);

        var pErr = Preparar(new AtenderModel(Substitute.For<ISender>().Responde(Fallo<IniciarValoracionMedicaResponse>("NO_ENCONTRADO"))) { Folio = Folio }, RolesUrgencias.Medico);
        await pErr.OnPostIniciarAsync(CancellationToken.None);
        Assert.False(pErr.ModelState.IsValid);
        Assert.Null(pErr.Aviso);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Atender_OnPostDiagnostico_ExitoLimpiaYPasaASecundario(bool exito)
    {
        var resp = new RegistrarDiagnosticoResponse(Guid.NewGuid(), Folio, "I21.9", "Infarto", TipoDiagnostico.Principal, CertezaDiagnostico.Definitivo, DateTimeOffset.UtcNow);
        var sender = Substitute.For<ISender>().Responde(exito ? Resultado<RegistrarDiagnosticoResponse>.Ok(resp) : Fallo<RegistrarDiagnosticoResponse>());
        var pagina = Preparar(new AtenderModel(sender)
        {
            Folio = Folio,
            Codigo = " i21.9 ",
            Tipo = TipoDiagnostico.Principal,
            Certeza = CertezaDiagnostico.Definitivo,
            Observaciones = "  "
        }, RolesUrgencias.Medico);

        await pagina.OnPostDiagnosticoAsync(CancellationToken.None);

        Assert.Equal(exito, pagina.DiagnosticoRegistrado is not null);
        Assert.Equal(exito ? null : " i21.9 ", pagina.Codigo);
        Assert.Equal(exito ? TipoDiagnostico.Secundario : TipoDiagnostico.Principal, pagina.Tipo);
        await SeEnvioUnaVez<RegistrarDiagnosticoCommand, RegistrarDiagnosticoResponse>(sender, c =>
            c.CodigoCie10 == "I21.9" && c.Observaciones == null);
    }

    // ---- Consentimiento Informado (CU16) ----

    [Fact]
    public async Task Consentimiento_OnGet_CargaCatalogoYToleraFalloDeQuirofano()
    {
        var catalogo = (IReadOnlyList<ProcedimientoQuirurgicoDto>)[new ProcedimientoQuirurgicoDto("CIR-01", "Apendicectomía", "Cirugía General", 60)];
        var pOk = Preparar(new ConsentimientoModel(Substitute.For<ISender>().Responde(Resultado<IReadOnlyList<ProcedimientoQuirurgicoDto>>.Ok(catalogo))) { Folio = $" {Folio} " }, RolesUrgencias.Medico);
        await pOk.OnGetAsync(CancellationToken.None);
        Assert.Equal(Folio, pOk.Folio);
        Assert.Single(pOk.Procedimientos);

        var pCaido = Preparar(new ConsentimientoModel(Substitute.For<ISender>().Lanza<IReadOnlyList<ProcedimientoQuirurgicoDto>>(new HttpRequestException("caído"))) { Folio = Folio }, RolesUrgencias.Medico);
        await pCaido.OnGetAsync(CancellationToken.None);
        Assert.Empty(pCaido.Procedimientos);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Consentimiento_OnPost_ExitoLimpia_FalloConserva(bool exito)
    {
        var resp = new RegistrarConsentimientoInformadoResponse(Guid.NewGuid(), Folio, "CIR-01", OtorganteConsentimiento.Familiar, true, DateTimeOffset.UtcNow, null);
        var sender = Substitute.For<ISender>()
            .Responde(Resultado<IReadOnlyList<ProcedimientoQuirurgicoDto>>.Ok([]))
            .Responde(exito ? Resultado<RegistrarConsentimientoInformadoResponse>.Ok(resp) : Fallo<RegistrarConsentimientoInformadoResponse>());
        var pagina = Preparar(new ConsentimientoModel(sender) { Folio = Folio }, RolesUrgencias.Medico);
        pagina.Datos.ClaveProcedimiento = " CIR-01 ";
        pagina.Datos.ActoAutorizado = " Cirugía ";
        pagina.Datos.RiesgosYBeneficios = " Sangrado / recuperación ";
        pagina.Datos.AutorizaContingencias = true;
        pagina.Datos.Otorgante = OtorganteConsentimiento.Familiar;
        pagina.Datos.NombreOtorgante = " María López ";
        pagina.Datos.Parentesco = " Esposa ";
        pagina.Datos.MotivoNoFirmaPaciente = "   ";
        pagina.Datos.Testigo1 = " Juan ";
        pagina.Datos.Testigo2 = " Pedro ";
        pagina.Datos.FirmadoEnPapel = true;

        await pagina.OnPostAsync(CancellationToken.None);

        Assert.Equal(exito, pagina.Registrado is not null);
        Assert.Equal(exito ? null : " CIR-01 ", pagina.Datos.ClaveProcedimiento);
        await SeEnvioUnaVez<RegistrarConsentimientoInformadoCommand, RegistrarConsentimientoInformadoResponse>(sender, c =>
            c.ClaveProcedimiento == "CIR-01" && c.Parentesco == "Esposa" && c.MotivoNoFirmaPaciente == null);
    }

    // ---- Imagenología (CU22) ----

    [Fact]
    public async Task Imagenologia_OnGet_SinFolioNoConsultaYConFolioMuestraEstado()
    {
        var dto = new EstadoEstudioImagenDto("IMG-001", "Radiografía", "INFORMADO", new DateTime(2026, 12, 12, 10, 0, 0, DateTimeKind.Utc), null, null, null);
        var sender = Substitute.For<ISender>().Responde(Resultado<EstadoEstudioImagenDto>.Ok(dto));

        var sinEstudio = Preparar(new ImagenologiaModel(sender) { Folio = $" {Folio} " }, RolesUrgencias.Medico);
        await sinEstudio.OnGetAsync(CancellationToken.None);
        Assert.Equal(Folio, sinEstudio.Folio);
        await NoSeEnvio<EstadoEstudioImagenDto>(sender);

        var conEstudio = Preparar(new ImagenologiaModel(sender) { Folio = Folio, FolioEstudio = " IMG-001 " }, RolesUrgencias.Medico);
        await conEstudio.OnGetAsync(CancellationToken.None);
        Assert.Same(dto, conEstudio.EstadoEstudio);
    }

    [Theory]
    [InlineData(true, "IMG-2026-01")]
    [InlineData(true, null)]
    [InlineData(false, null)]
    public async Task Imagenologia_OnPostSolicitar_ActualizaFolioEstudioYLimpiaIndicaciones(bool exito, string? folioImg)
    {
        var resp = new SolicitarEstudioImagenResponse(Folio, Guid.NewGuid(), folioImg, "Radiografía", "Urgente", folioImg is null ? "PENDIENTE" : "SOLICITADO", folioImg is null);
        var sender = Substitute.For<ISender>().Responde(exito ? Resultado<SolicitarEstudioImagenResponse>.Ok(resp) : Fallo<SolicitarEstudioImagenResponse>());
        var pagina = Preparar(new ImagenologiaModel(sender)
        {
            Folio = Folio,
            Estudio = TipoEstudioImagen.Tomografia,
            Prioridad = PrioridadEstudioImagen.Normal,
            Indicaciones = " Descartar hemorragia ",
            FolioEstudio = "IMG-PREV"
        }, RolesUrgencias.Medico);

        await pagina.OnPostSolicitarAsync(CancellationToken.None);

        Assert.Equal(exito, pagina.Solicitud is not null);
        Assert.Equal(exito ? null : " Descartar hemorragia ", pagina.Indicaciones);
        var esperado = exito && folioImg is not null ? folioImg : "IMG-PREV";
        Assert.Equal(esperado, pagina.FolioEstudio);
    }

    [Fact]
    public async Task PaginasValoracion_ConCamposNulos_AplicanFallbacksSinExcepciones()
    {
        var sender = Substitute.For<ISender>()
            .Responde(Fallo<RegistrarNotaInicialResponse>())
            .Responde(Fallo<RegistrarNotaEvolucionResponse>())
            .Responde(Fallo<RegistrarConsentimientoInformadoResponse>())
            .Responde(Fallo<IReadOnlyList<ProcedimientoQuirurgicoDto>>())
            .Responde(Fallo<SolicitudSangreResponse>())
            .Responde(Fallo<IniciarValoracionMedicaResponse>())
            .Responde(Fallo<RegistrarDiagnosticoResponse>())
            .Responde(Fallo<IReadOnlyList<DiagnosticoCie10Dto>>())
            .Responde(Fallo<SolicitarEstudioImagenResponse>())
            .Responde(Fallo<EstadoEstudioImagenDto>())
            .Responde(Fallo<PrescribirMedicamentoResponse>());

        var notas = Preparar(new NotasModel(sender), RolesUrgencias.Medico);
        notas.OnGet();
        await notas.OnPostInicialAsync(CancellationToken.None);
        await notas.OnPostEvolucionAsync(CancellationToken.None);

        var cons = Preparar(new ConsentimientoModel(sender), RolesUrgencias.Medico);
        await cons.OnGetAsync(CancellationToken.None);
        await cons.OnPostAsync(CancellationToken.None);

        var sangre = Preparar(new SangreModel(sender), RolesUrgencias.Medico);
        sangre.OnGet();
        await sangre.OnPostAdicionalesAsync(CancellationToken.None);
        await sangre.OnPostEstadoAsync(CancellationToken.None);

        var atender = Preparar(new AtenderModel(sender) { Buscar = "infarto" }, RolesUrgencias.Medico);
        await atender.OnGetAsync(CancellationToken.None);
        await atender.OnPostIniciarAsync(CancellationToken.None);
        await atender.OnPostDiagnosticoAsync(CancellationToken.None);

        var img = Preparar(new ImagenologiaModel(sender) { FolioEstudio = "IMG-X" }, RolesUrgencias.Medico);
        await img.OnGetAsync(CancellationToken.None);
        await img.OnPostSolicitarAsync(CancellationToken.None);

        var med = Preparar(new MedicamentosModel(sender)
        {
            Partidas = [new MedicamentosModel.PartidaFormulario { Clave = "SIM-MED-001", Dosis = null, Frecuencia = null }]
        }, RolesUrgencias.Medico);
        med.OnGet();
        await med.OnPostPrescribirAsync(CancellationToken.None);

        Assert.False(notas.ModelState.IsValid);
        Assert.False(cons.ModelState.IsValid);
    }

    private static bool EsConsultaAlergia(object solicitud, string texto) =>
        solicitud is ValidarAlergiasQuery q && q.Medicamento.Contains(texto, StringComparison.Ordinal);
}
