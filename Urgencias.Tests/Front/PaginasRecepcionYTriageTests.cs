using NSubstitute;
using Urgencias.Application.CasosUso.Recepcion.RegistrarIngresoUrgencias;
using Urgencias.Application.CasosUso.Recepcion.RegistrarPacienteNoIdentificado;
using Urgencias.Application.CasosUso.Recepcion.ValidarDerechohabiencia;
using Urgencias.Application.CasosUso.Triage.AsignarPacienteAConsultorio;
using Urgencias.Application.CasosUso.Triage.ClasificarPrioridad;
using Urgencias.Application.CasosUso.Triage.RegistrarSignosVitales;
using Urgencias.Application.Comun;
using Urgencias.Application.Comun.Excepciones;
using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Domain.Constantes;
using Urgencias.Domain.Enums;
using Urgencias.Web.Pages.Recepcion;
using Urgencias.Web.Pages.Triage;
using Xunit;
using static Urgencias.Tests.Front.PaginaPruebas;
using EstadoPisoModel = Urgencias.Web.Pages.Piso.EstadoModel;

namespace Urgencias.Tests.Front;

/// <summary>PageModels de Recepción y Triage, y el manejo de errores común de PaginaUrgenciasModel (Persona C).</summary>
public sealed class PaginasRecepcionYTriageTests
{
    private static readonly Guid Paciente = Guid.Parse("5b2e8c14-7a3d-4f6e-9b10-2c4d6e8fa020");

    // ---- Manejo de errores común (PaginaUrgenciasModel.EjecutarAsync) ----

    public static TheoryData<Exception, string> ErroresComunes => new()
    {
        { new AccesoDenegadoException(), "permiso" },
        { new NoAutenticadoException(), "sesión expiró" },
        { new TimeoutException(), "no está disponible" },
        { new HttpRequestException("caído"), "no está disponible" }
    };

    [Theory]
    [MemberData(nameof(ErroresComunes))]
    public async Task EjecutarAsync_ConvierteExcepcionesEnMensajeParaLaPantalla(Exception excepcion, string mensaje)
    {
        var sender = Substitute.For<MediatR.ISender>().Lanza<EstadoSolicitudIngresoPisoDto>(excepcion);
        var pagina = Preparar(new EstadoPisoModel(sender) { Folio = "PH-RC-1" }, RolesUrgencias.Medico);

        await pagina.OnGetAsync(CancellationToken.None);

        Assert.False(pagina.ModelState.IsValid);
        Assert.Contains(mensaje, Errores(pagina));
        Assert.Null(pagina.Solicitud);
    }

    [Fact]
    public async Task EjecutarAsync_ValidacionNegocio_PoneCadaErrorEnSuCampo()
    {
        var errores = new Dictionary<string, string[]> { ["FolioSolicitud"] = ["El folio no es válido."] };
        var sender = Substitute.For<MediatR.ISender>().Lanza<EstadoSolicitudIngresoPisoDto>(new ValidacionNegocioException(errores));
        var pagina = Preparar(new EstadoPisoModel(sender) { Folio = "x" }, RolesUrgencias.Medico);

        await pagina.OnGetAsync(CancellationToken.None);

        Assert.Contains("El folio no es válido.", pagina.ModelState["FolioSolicitud"]!.Errors.Select(e => e.ErrorMessage));
    }

    [Fact]
    public async Task EstadoPiso_SinFolio_NoConsulta()
    {
        var sender = Substitute.For<MediatR.ISender>();
        var pagina = Preparar(new EstadoPisoModel(sender), RolesUrgencias.Medico);

        await pagina.OnGetAsync(CancellationToken.None);

        await NoSeEnvio<EstadoSolicitudIngresoPisoDto>(sender);
    }

    [Fact]
    public async Task EstadoPiso_ConFolio_MuestraLaSolicitud()
    {
        var dto = new EstadoSolicitudIngresoPisoDto("PH-RC-1", Folio, "ASIGNADA", null, new CamaAsignadaDto("Habitación 2 · Cama A", null, null));
        var sender = Substitute.For<MediatR.ISender>().Responde(Resultado<EstadoSolicitudIngresoPisoDto>.Ok(dto));
        var pagina = Preparar(new EstadoPisoModel(sender) { Folio = " PH-RC-1 " }, RolesUrgencias.Medico);

        await pagina.OnGetAsync(CancellationToken.None);

        Assert.Same(dto, pagina.Solicitud);
    }

    // ---- Recepción ----

    private static ValidarDerechohabienciaResponse Validacion(bool permitido) => new(
        Guid.NewGuid(), Paciente,
        permitido ? EstadoDerechohabiencia.Vigente : EstadoDerechohabiencia.Vencido,
        permitido, "Trabajador", permitido ? null : "Vigencia vencida", permitido ? null : "TS-AV-1", DateTimeOffset.UtcNow);

    private static RegistrarIngresoUrgenciasResponse Ingreso() => new(
        Guid.NewGuid(), Folio, Paciente, "Paciente Prueba", 35, false, EstadoIngresoUrgencias.EnEsperaDeTriage, DateTimeOffset.UtcNow, null);

    [Fact]
    public async Task Registrar_UuidInvalido_AvisaSinLlamarATrabajoSocial()
    {
        var sender = Substitute.For<MediatR.ISender>();
        var pagina = Preparar(new RegistrarModel(sender), RolesUrgencias.Recepcionista);
        pagina.Ingreso.PacienteUuid = "no-es-uuid";

        await pagina.OnPostIngresoAsync(CancellationToken.None);

        Assert.Contains("UUID", Errores(pagina));
        await NoSeEnvio<ValidarDerechohabienciaResponse>(sender);
    }

    [Fact]
    public async Task Registrar_DerechohabienciaVencida_NoRegistraElIngreso()
    {
        var sender = Substitute.For<MediatR.ISender>().Responde(Resultado<ValidarDerechohabienciaResponse>.Ok(Validacion(false)));
        var pagina = Preparar(new RegistrarModel(sender), RolesUrgencias.Recepcionista);
        pagina.Ingreso.PacienteUuid = Paciente.ToString();

        await pagina.OnPostIngresoAsync(CancellationToken.None);

        Assert.Contains("Vencido", Errores(pagina));
        Assert.Null(pagina.IngresoRegistrado);
        await NoSeEnvio<RegistrarIngresoUrgenciasResponse>(sender);
    }

    [Fact]
    public async Task Registrar_ValidacionFalla_NoSigue()
    {
        var sender = Substitute.For<MediatR.ISender>().Responde(Fallo<ValidarDerechohabienciaResponse>("TRABAJO_SOCIAL_NO_DISPONIBLE"));
        var pagina = Preparar(new RegistrarModel(sender), RolesUrgencias.Recepcionista);
        pagina.Ingreso.PacienteUuid = Paciente.ToString();

        await pagina.OnPostIngresoAsync(CancellationToken.None);

        Assert.Null(pagina.Validacion);
        Assert.False(pagina.ModelState.IsValid);
    }

    [Fact]
    public async Task Registrar_Vigente_RegistraConLosDatosCapturadosYLimpiaElFormulario()
    {
        var sender = Substitute.For<MediatR.ISender>()
            .Responde(Resultado<ValidarDerechohabienciaResponse>.Ok(Validacion(true)))
            .Responde(Resultado<RegistrarIngresoUrgenciasResponse>.Ok(Ingreso()));
        var pagina = Preparar(new RegistrarModel(sender), RolesUrgencias.Recepcionista);
        pagina.Ingreso.PacienteUuid = $" {Paciente} ";
        pagina.Ingreso.MotivoConsulta = " Fiebre ";
        pagina.Ingreso.ResponsableNombre = "  ";
        pagina.Ingreso.ResponsableTelefono = "6181234567";

        await pagina.OnPostIngresoAsync(CancellationToken.None);

        Assert.Equal(Folio, pagina.IngresoRegistrado!.Folio);
        Assert.Null(pagina.Ingreso.PacienteUuid);
        await SeEnvioUnaVez<RegistrarIngresoUrgenciasCommand, RegistrarIngresoUrgenciasResponse>(sender, c =>
            c.PacienteUuid == Paciente && c.MotivoConsulta == "Fiebre" &&
            c.ResponsableNombre == null && c.ResponsableTelefono == "6181234567");
    }

    [Fact]
    public async Task Registrar_IngresoRechazado_ConservaElFormulario()
    {
        var sender = Substitute.For<MediatR.ISender>()
            .Responde(Resultado<ValidarDerechohabienciaResponse>.Ok(Validacion(true)))
            .Responde(Fallo<RegistrarIngresoUrgenciasResponse>("INGRESO_ACTIVO_DUPLICADO"));
        var pagina = Preparar(new RegistrarModel(sender), RolesUrgencias.Recepcionista);
        pagina.Ingreso.PacienteUuid = Paciente.ToString();

        await pagina.OnPostIngresoAsync(CancellationToken.None);

        Assert.Null(pagina.IngresoRegistrado);
        Assert.Equal(Paciente.ToString(), pagina.Ingreso.PacienteUuid);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RegistrarNoIdentificado_ExitoLimpia_FalloConserva(bool exito)
    {
        var respuesta = new RegistrarPacienteNoIdentificadoResponse(
            Guid.NewGuid(), "PROV-1", Guid.NewGuid(), EstadoIngresoUrgencias.EnEsperaDeTriage, DateTimeOffset.UtcNow, "TS-1");
        var sender = Substitute.For<MediatR.ISender>().Responde(
            exito ? Resultado<RegistrarPacienteNoIdentificadoResponse>.Ok(respuesta) : Fallo<RegistrarPacienteNoIdentificadoResponse>());
        var pagina = Preparar(new RegistrarModel(sender), RolesUrgencias.Recepcionista);
        pagina.NoIdentificado.MotivoConsulta = "Inconsciente";
        pagina.NoIdentificado.DescripcionFisica = "Hombre adulto";
        pagina.NoIdentificado.SexoAparente = "M";
        pagina.NoIdentificado.EdadEstimadaAnios = 40;

        await pagina.OnPostNoIdentificadoAsync(CancellationToken.None);

        Assert.Equal(exito, pagina.IngresoProvisional is not null);
        Assert.Equal(exito ? null : "Inconsciente", pagina.NoIdentificado.MotivoConsulta);
    }

    [Fact]
    public void Registrar_OnGet_NoHaceNada()
    {
        var pagina = Preparar(new RegistrarModel(Substitute.For<MediatR.ISender>()), RolesUrgencias.Recepcionista);
        pagina.OnGet();
        Assert.True(pagina.ModelState.IsValid);
    }

    // ---- Triage ----

    private static ClasificarPrioridadResponse Clasificacion(string? consultorio) => new(
        Folio, Guid.NewGuid(), PrioridadTriage.Naranja, null, false, false, EstadoIngresoUrgencias.EnEsperaDeAtencion,
        consultorio, consultorio is null ? null : "Consultorio 1", consultorio is null ? null : "Dra. X", 1, DateTimeOffset.UtcNow);

    private static MediatR.ISender SenderTriage(bool signosOk, bool clasificacionOk, string? consultorio, bool asignacionOk) =>
        Substitute.For<MediatR.ISender>()
            .Responde(signosOk
                ? Resultado<RegistrarSignosVitalesResponse>.Ok(new RegistrarSignosVitalesResponse(Guid.NewGuid(), Folio, 1, DateTimeOffset.UtcNow))
                : Fallo<RegistrarSignosVitalesResponse>())
            .Responde(clasificacionOk ? Resultado<ClasificarPrioridadResponse>.Ok(Clasificacion(consultorio)) : Fallo<ClasificarPrioridadResponse>())
            .Responde(asignacionOk
                ? Resultado<AsignarPacienteAConsultorioResponse>.Ok(new AsignarPacienteAConsultorioResponse(
                    Folio, PrioridadTriage.Naranja, "C2", "Consultorio 2", "Adultos", "M1", "Dr. Y", 3, 10, 30))
                : Fallo<AsignarPacienteAConsultorioResponse>());

    [Fact]
    public async Task Triage_SignosRechazados_NoClasifica()
    {
        var sender = SenderTriage(signosOk: false, clasificacionOk: true, consultorio: null, asignacionOk: true);
        var pagina = Preparar(new ClasificarModel(sender) { Folio = Folio }, RolesUrgencias.Enfermeria);

        await pagina.OnPostAsync(CancellationToken.None);

        Assert.Null(pagina.Clasificacion);
        await NoSeEnvio<ClasificarPrioridadResponse>(sender);
    }

    [Fact]
    public async Task Triage_ClasificacionRechazada_NoAsignaConsultorio()
    {
        var sender = SenderTriage(signosOk: true, clasificacionOk: false, consultorio: null, asignacionOk: true);
        var pagina = Preparar(new ClasificarModel(sender) { Folio = Folio }, RolesUrgencias.Enfermeria);

        await pagina.OnPostAsync(CancellationToken.None);

        Assert.Null(pagina.Clasificacion);
        await NoSeEnvio<AsignarPacienteAConsultorioResponse>(sender);
    }

    [Fact]
    public async Task Triage_SinConsultorio_LoAsigna()
    {
        var sender = SenderTriage(signosOk: true, clasificacionOk: true, consultorio: null, asignacionOk: true);
        var pagina = Preparar(new ClasificarModel(sender) { Folio = Folio }, RolesUrgencias.Enfermeria);
        pagina.Datos.Observaciones = "  ";
        pagina.Datos.Justificacion = " Hipoxemia ";

        await pagina.OnPostAsync(CancellationToken.None);

        Assert.Equal("Consultorio 2", pagina.Asignacion!.ConsultorioNombre);
        await SeEnvioUnaVez<RegistrarSignosVitalesCommand, RegistrarSignosVitalesResponse>(sender, c => c.Observaciones == null);
        await SeEnvioUnaVez<ClasificarPrioridadCommand, ClasificarPrioridadResponse>(sender, c => c.Justificacion == "Hipoxemia");
    }

    [Fact]
    public async Task Triage_AsignacionFalla_ConservaLaClasificacion()
    {
        var sender = SenderTriage(signosOk: true, clasificacionOk: true, consultorio: null, asignacionOk: false);
        var pagina = Preparar(new ClasificarModel(sender) { Folio = Folio }, RolesUrgencias.Enfermeria);

        await pagina.OnPostAsync(CancellationToken.None);

        Assert.NotNull(pagina.Clasificacion);
        Assert.Null(pagina.Asignacion);
    }

    [Fact]
    public async Task Triage_ConsultorioYaAsignado_NoLoVuelveAAsignar()
    {
        var sender = SenderTriage(signosOk: true, clasificacionOk: true, consultorio: "REANIMACION", asignacionOk: true);
        var pagina = Preparar(new ClasificarModel(sender) { Folio = Folio }, RolesUrgencias.Enfermeria);
        pagina.Datos.Observaciones = "Diaforético";

        await pagina.OnPostAsync(CancellationToken.None);

        Assert.Null(pagina.Asignacion);
        await NoSeEnvio<AsignarPacienteAConsultorioResponse>(sender);
    }

    [Fact]
    public void Triage_OnGet_RecortaElFolio()
    {
        var pagina = Preparar(new ClasificarModel(Substitute.For<MediatR.ISender>()) { Folio = $" {Folio} " }, RolesUrgencias.Enfermeria);
        pagina.OnGet();
        Assert.Equal(Folio, pagina.Folio);
    }
}
