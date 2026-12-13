using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Urgencias.Application.CasosUso.Estabilizacion.RegistrarManiobraEstabilizacion;
using Urgencias.Application.CasosUso.Medicamentos.RegistrarAdministracionMedicamento;
using Urgencias.Application.CasosUso.Procedimientos.RegistrarConsentimientoInformado;
using Urgencias.Application.CasosUso.Procedimientos.RegistrarProcedimiento;
using Urgencias.Application.CasosUso.Valoracion.IniciarValoracionMedica;
using Urgencias.Application.CasosUso.Valoracion.RegistrarDiagnostico;
using Urgencias.Application.CasosUso.Valoracion.RegistrarNotaInicial;
using Urgencias.Application.Comun.Seguridad;
using Urgencias.Application.ModulosExternos;
using Urgencias.Application.Repositorios;
using Urgencias.Domain.Constantes;
using Urgencias.Domain.Entidades;
using Urgencias.Domain.Enums;
using Xunit;

namespace Urgencias.Tests.CasosUso;

/// <summary>
/// Ramas que faltaban en los casos clínicos de B (CU11–CU17 y CU20): folio, egreso, datos opcionales
/// vacíos o con texto, usuario sin rol y la escritura que falla porque el folio cambió de estado.
/// </summary>
public sealed class RamasHandlersClinicosTests
{
    private const string Folio = "URG-20261213-00000601";

    private readonly IIngresoUrgenciasRepositorio _ingresos = Substitute.For<IIngresoUrgenciasRepositorio>();
    private readonly IRegistroClinicoRepositorio _registroClinico = Substitute.For<IRegistroClinicoRepositorio>();
    private readonly ICatalogoCie10Repositorio _catalogo = Substitute.For<ICatalogoCie10Repositorio>();
    private readonly IExpedienteClinicoCliente _expediente = Substitute.For<IExpedienteClinicoCliente>();
    private readonly IUsuarioActual _usuario = Substitute.For<IUsuarioActual>();

    public RamasHandlersClinicosTests()
    {
        _usuario.UsuarioId.Returns("med-01");
        _usuario.Nombre.Returns("Dra. Prueba");
        _usuario.Rol.Returns(RolesUrgencias.Medico);
        _usuario.PersonalUuid.Returns((Guid?)Guid.NewGuid());
    }

    private IngresoUrgencias CrearIngreso(EstadoIngresoUrgencias estado = EstadoIngresoUrgencias.EnAtencion)
    {
        var ingreso = new IngresoUrgencias
        {
            Folio = Folio,
            PacienteUuid = Guid.NewGuid(),
            MotivoConsulta = "Dolor torácico",
            Estado = estado
        };
        _ingresos.ObtenerPorFolioAsync(Folio, Arg.Any<CancellationToken>()).Returns(ingreso);
        return ingreso;
    }

    // ---------- CU14: maniobra de estabilización ----------

    private RegistrarManiobraEstabilizacionHandler HandlerManiobra() => new(_ingresos, _registroClinico, _usuario);

    private static RegistrarManiobraEstabilizacionCommand Maniobra(DateTimeOffset? fin = null, string? observaciones = null) =>
        new(Folio, TipoManiobraEstabilizacion.Oxigenoterapia, DateTimeOffset.UtcNow, ResultadoManiobra.Estabilizado,
            fin, CodigoActivado.Ninguno, observaciones);

    [Fact]
    public async Task Maniobra_FolioInexistente_DevuelveFolioNoEncontrado()
    {
        _ingresos.ObtenerPorFolioAsync(Folio, Arg.Any<CancellationToken>()).Returns((IngresoUrgencias?)null);

        var resultado = await HandlerManiobra().Handle(Maniobra(), CancellationToken.None);

        Assert.Equal("FOLIO_NO_ENCONTRADO", resultado.CodigoError);
    }

    [Fact]
    public async Task Maniobra_SinFinNiObservacionesYUsuarioSinRol_GuardaVacios()
    {
        var ingreso = CrearIngreso();
        _usuario.Rol.Returns((string?)null);
        RegistroManiobraEstabilizacion? guardada = null;
        _registroClinico.AgregarManiobraAsync(ingreso.Id, Arg.Do<RegistroManiobraEstabilizacion>(m => guardada = m), Arg.Any<CancellationToken>())
            .Returns(true);

        var resultado = await HandlerManiobra().Handle(Maniobra(), CancellationToken.None);

        Assert.True(resultado.Exito);
        Assert.NotNull(guardada);
        Assert.Null(guardada.FinUtc);
        Assert.Null(guardada.Observaciones);
        Assert.Equal(string.Empty, guardada.RolRegistro);
    }

    [Fact]
    public async Task Maniobra_ConFinYObservaciones_LasGuardaLimpiasYEnUtc()
    {
        var ingreso = CrearIngreso();
        RegistroManiobraEstabilizacion? guardada = null;
        _registroClinico.AgregarManiobraAsync(ingreso.Id, Arg.Do<RegistroManiobraEstabilizacion>(m => guardada = m), Arg.Any<CancellationToken>())
            .Returns(true);
        var fin = DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(-6));

        var resultado = await HandlerManiobra().Handle(Maniobra(fin, "  Respondió al oxígeno  "), CancellationToken.None);

        Assert.True(resultado.Exito);
        Assert.NotNull(guardada);
        Assert.Equal(TimeSpan.Zero, guardada.FinUtc?.Offset);
        Assert.Equal("Respondió al oxígeno", guardada.Observaciones);
        Assert.Equal(RolesUrgencias.Medico, guardada.RolRegistro);
    }

    [Fact]
    public async Task Maniobra_EgresadoMientrasSeGuardaba_DevuelveIngresoNoActivo()
    {
        var ingreso = CrearIngreso();
        _registroClinico.AgregarManiobraAsync(ingreso.Id, Arg.Any<RegistroManiobraEstabilizacion>(), Arg.Any<CancellationToken>())
            .Returns(false);

        var resultado = await HandlerManiobra().Handle(Maniobra(), CancellationToken.None);

        Assert.Equal("INGRESO_NO_ACTIVO", resultado.CodigoError);
    }

    // ---------- CU17: procedimiento ----------

    private RegistrarProcedimientoHandler HandlerProcedimiento() => new(_ingresos, _registroClinico, _usuario);

    [Fact]
    public async Task Procedimiento_IngresoEgresado_DevuelveIngresoNoActivo()
    {
        CrearIngreso(EstadoIngresoUrgencias.Egresado);

        var resultado = await HandlerProcedimiento().Handle(
            new RegistrarProcedimientoCommand(Folio, TipoProcedimiento.Curacion), CancellationToken.None);

        Assert.Equal("INGRESO_NO_ACTIVO", resultado.CodigoError);
    }

    [Fact]
    public async Task Procedimiento_SinTextosYUsuarioSinRol_GuardaVacios()
    {
        var ingreso = CrearIngreso();
        _usuario.Rol.Returns((string?)null);
        RegistroProcedimiento? guardado = null;
        _registroClinico.AgregarProcedimientoAsync(ingreso.Id, Arg.Do<RegistroProcedimiento>(p => guardado = p), Arg.Any<CancellationToken>())
            .Returns(true);

        var resultado = await HandlerProcedimiento().Handle(
            new RegistrarProcedimientoCommand(Folio, TipoProcedimiento.Curacion), CancellationToken.None);

        Assert.True(resultado.Exito);
        Assert.NotNull(guardado);
        Assert.Null(guardado.Descripcion);
        Assert.Null(guardado.RegionAnatomica);
        Assert.Null(guardado.Observaciones);
        Assert.Equal(string.Empty, guardado.RolRegistro);
    }

    [Fact]
    public async Task Procedimiento_ConTextos_LosGuardaLimpios()
    {
        var ingreso = CrearIngreso();
        RegistroProcedimiento? guardado = null;
        _registroClinico.AgregarProcedimientoAsync(ingreso.Id, Arg.Do<RegistroProcedimiento>(p => guardado = p), Arg.Any<CancellationToken>())
            .Returns(true);

        var resultado = await HandlerProcedimiento().Handle(
            new RegistrarProcedimientoCommand(Folio, TipoProcedimiento.Otro, " Drenaje de absceso ", " Glúteo derecho ", " Sin complicaciones "),
            CancellationToken.None);

        Assert.True(resultado.Exito);
        Assert.NotNull(guardado);
        Assert.Equal("Drenaje de absceso", guardado.Descripcion);
        Assert.Equal("Glúteo derecho", guardado.RegionAnatomica);
        Assert.Equal("Sin complicaciones", guardado.Observaciones);
    }

    [Fact]
    public async Task Procedimiento_CambioDeEstadoMientrasSeGuardaba_DevuelveIngresoNoActivo()
    {
        var ingreso = CrearIngreso();
        _registroClinico.AgregarProcedimientoAsync(ingreso.Id, Arg.Any<RegistroProcedimiento>(), Arg.Any<CancellationToken>())
            .Returns(false);

        var resultado = await HandlerProcedimiento().Handle(
            new RegistrarProcedimientoCommand(Folio, TipoProcedimiento.Curacion), CancellationToken.None);

        Assert.Equal("INGRESO_NO_ACTIVO", resultado.CodigoError);
    }

    // ---------- CU16: consentimiento informado ----------

    private RegistrarConsentimientoInformadoHandler HandlerConsentimiento() => new(_ingresos, _registroClinico, _usuario);

    private static RegistrarConsentimientoInformadoCommand Consentimiento(
        OtorganteConsentimiento otorgante, string? parentesco, string? motivoNoFirma) =>
        new(Folio, "SUTURA", "Sutura de herida", "Riesgo de infección; beneficio: cierre", true, otorgante,
            "Nombre del otorgante", "Testigo Uno", "Testigo Dos", true, true, parentesco, motivoNoFirma);

    [Fact]
    public async Task Consentimiento_DeFamiliar_GuardaParentescoYMotivoLimpios()
    {
        var ingreso = CrearIngreso();
        ConsentimientoInformado? guardado = null;
        _registroClinico.AgregarConsentimientoInformadoAsync(
                ingreso.Id, Arg.Do<ConsentimientoInformado>(c => guardado = c), Arg.Any<CancellationToken>())
            .Returns(true);

        var resultado = await HandlerConsentimiento().Handle(
            Consentimiento(OtorganteConsentimiento.Familiar, " Hija ", " Paciente inconsciente "), CancellationToken.None);

        Assert.True(resultado.Exito);
        Assert.NotNull(guardado);
        Assert.Equal("Hija", guardado.Parentesco);
        Assert.Equal("Paciente inconsciente", guardado.MotivoNoFirmaPaciente);
    }

    [Theory]
    [InlineData(OtorganteConsentimiento.Paciente, "Motivo que no aplica")]
    [InlineData(OtorganteConsentimiento.Tutor, "   ")]
    public async Task Consentimiento_SinMotivoValido_NoGuardaMotivoNiParentescoVacio(OtorganteConsentimiento otorgante, string motivo)
    {
        var ingreso = CrearIngreso();
        ConsentimientoInformado? guardado = null;
        _registroClinico.AgregarConsentimientoInformadoAsync(
                ingreso.Id, Arg.Do<ConsentimientoInformado>(c => guardado = c), Arg.Any<CancellationToken>())
            .Returns(true);

        var resultado = await HandlerConsentimiento().Handle(Consentimiento(otorgante, "  ", motivo), CancellationToken.None);

        Assert.True(resultado.Exito);
        Assert.NotNull(guardado);
        Assert.Null(guardado.Parentesco);
        Assert.Null(guardado.MotivoNoFirmaPaciente);
    }

    [Fact]
    public async Task Consentimiento_EgresadoMientrasSeGuardaba_DevuelveIngresoNoActivo()
    {
        var ingreso = CrearIngreso();
        _registroClinico.AgregarConsentimientoInformadoAsync(ingreso.Id, Arg.Any<ConsentimientoInformado>(), Arg.Any<CancellationToken>())
            .Returns(false);

        var resultado = await HandlerConsentimiento().Handle(
            Consentimiento(OtorganteConsentimiento.Paciente, null, null), CancellationToken.None);

        Assert.Equal("INGRESO_NO_ACTIVO", resultado.CodigoError);
    }

    // ---------- CU20: administración de medicamento ----------

    private RegistrarAdministracionMedicamentoHandler HandlerAdministracion() => new(_ingresos, _registroClinico, _usuario);

    private static RegistrarAdministracionMedicamentoCommand Administracion(string? clave, string? observaciones) =>
        new(Folio, " Ketorolaco ", 30m, UnidadDosis.Mg, ViaAdministracion.Intravenosa, DateTimeOffset.UtcNow, clave, observaciones);

    [Fact]
    public async Task Administracion_SinClaveNiObservacionesYUsuarioSinRol_GuardaVacios()
    {
        var ingreso = CrearIngreso();
        _usuario.Rol.Returns((string?)null);
        RegistroAdministracionMedicamento? guardada = null;
        _registroClinico.AgregarAdministracionMedicamentoAsync(
                ingreso.Id, Arg.Do<RegistroAdministracionMedicamento>(a => guardada = a), Arg.Any<CancellationToken>())
            .Returns(true);

        var resultado = await HandlerAdministracion().Handle(Administracion("  ", null), CancellationToken.None);

        Assert.True(resultado.Exito);
        Assert.NotNull(guardada);
        Assert.Equal("Ketorolaco", guardada.Medicamento);
        Assert.Null(guardada.ClaveCuadroBasico);
        Assert.Null(guardada.Observaciones);
        Assert.Equal(string.Empty, guardada.RolRegistro);
    }

    [Fact]
    public async Task Administracion_ConClaveYObservaciones_LasGuardaLimpias()
    {
        var ingreso = CrearIngreso();
        RegistroAdministracionMedicamento? guardada = null;
        _registroClinico.AgregarAdministracionMedicamentoAsync(
                ingreso.Id, Arg.Do<RegistroAdministracionMedicamento>(a => guardada = a), Arg.Any<CancellationToken>())
            .Returns(true);

        var resultado = await HandlerAdministracion().Handle(
            Administracion(" 010.000.3417.00 ", " Sin reacción "), CancellationToken.None);

        Assert.True(resultado.Exito);
        Assert.NotNull(guardada);
        Assert.Equal("010.000.3417.00", guardada.ClaveCuadroBasico);
        Assert.Equal("Sin reacción", guardada.Observaciones);
    }

    [Fact]
    public async Task Administracion_EgresadoMientrasSeGuardaba_DevuelveIngresoNoActivo()
    {
        var ingreso = CrearIngreso();
        _registroClinico.AgregarAdministracionMedicamentoAsync(
                ingreso.Id, Arg.Any<RegistroAdministracionMedicamento>(), Arg.Any<CancellationToken>())
            .Returns(false);

        var resultado = await HandlerAdministracion().Handle(Administracion(null, null), CancellationToken.None);

        Assert.Equal("INGRESO_NO_ACTIVO", resultado.CodigoError);
    }

    // ---------- CU13: diagnóstico ----------

    private RegistrarDiagnosticoHandler HandlerDiagnostico() => new(_ingresos, _registroClinico, _catalogo, _usuario);

    private void ConCatalogo(string codigo, string descripcion) =>
        _catalogo.ObtenerPorCodigoAsync(codigo, Arg.Any<CancellationToken>()).Returns(DiagnosticoCie10.Crear(codigo, descripcion));

    [Fact]
    public async Task Diagnostico_IngresoEgresado_DevuelveIngresoNoActivo()
    {
        CrearIngreso(EstadoIngresoUrgencias.Egresado);

        var resultado = await HandlerDiagnostico().Handle(
            new RegistrarDiagnosticoCommand(Folio, "I21.9", TipoDiagnostico.Principal, CertezaDiagnostico.Definitivo),
            CancellationToken.None);

        Assert.Equal("INGRESO_NO_ACTIVO", resultado.CodigoError);
    }

    [Fact]
    public async Task Diagnostico_SecundarioConPrincipalYaRegistrado_SeAgrega()
    {
        var ingreso = CrearIngreso();
        ingreso.Diagnosticos.Add(new RegistroDiagnostico
        {
            CodigoCie10 = "I21.9", Tipo = TipoDiagnostico.Principal, Certeza = CertezaDiagnostico.Definitivo
        });
        ConCatalogo("J45.9", "Asma, no especificada");
        _registroClinico.AgregarDiagnosticoAsync(ingreso.Id, Arg.Any<RegistroDiagnostico>(), Arg.Any<CancellationToken>())
            .Returns(true);

        var resultado = await HandlerDiagnostico().Handle(
            new RegistrarDiagnosticoCommand(Folio, "J45.9", TipoDiagnostico.Secundario, CertezaDiagnostico.Definitivo),
            CancellationToken.None);

        Assert.True(resultado.Exito);
    }

    [Fact]
    public async Task Diagnostico_PrincipalDefinitivoTrasUnPresuntivo_SeAgrega()
    {
        var ingreso = CrearIngreso();
        ingreso.Diagnosticos.Add(new RegistroDiagnostico
        {
            CodigoCie10 = "I21.9", Tipo = TipoDiagnostico.Principal, Certeza = CertezaDiagnostico.Presuntivo
        });
        ConCatalogo("I21.9", "Infarto agudo del miocardio, sin otra especificación");
        _registroClinico.AgregarDiagnosticoAsync(ingreso.Id, Arg.Any<RegistroDiagnostico>(), Arg.Any<CancellationToken>())
            .Returns(true);

        var resultado = await HandlerDiagnostico().Handle(
            new RegistrarDiagnosticoCommand(Folio, "I21.9", TipoDiagnostico.Principal, CertezaDiagnostico.Definitivo),
            CancellationToken.None);

        Assert.True(resultado.Exito);
    }

    // ---------- CU12: nota inicial ----------

    private RegistrarNotaInicialHandler HandlerNotaInicial() => new(_ingresos, _registroClinico, _usuario);

    [Theory]
    [InlineData(null, null, null, null)]
    [InlineData("  Alerta y orientado  ", "  Troponina elevada  ", "Alerta y orientado", "Troponina elevada")]
    public async Task NotaInicial_EstadoMentalYResultadosOpcionales(
        string? estadoMental, string? resultados, string? mentalEsperado, string? resultadosEsperado)
    {
        var ingreso = CrearIngreso();
        ingreso.Diagnosticos.Add(new RegistroDiagnostico
        {
            CodigoCie10 = "I21.9", Tipo = TipoDiagnostico.Principal, Certeza = CertezaDiagnostico.Presuntivo
        });
        NotaInicialUrgencias? guardada = null;
        _registroClinico.RegistrarNotaInicialAsync(ingreso.Id, Arg.Do<NotaInicialUrgencias>(n => guardada = n), Arg.Any<CancellationToken>())
            .Returns(true);

        var resultado = await HandlerNotaInicial().Handle(
            new RegistrarNotaInicialCommand(Folio, "Dolor de 2 horas", "TA 150/90", "Monitoreo", "Reservado", estadoMental, resultados),
            CancellationToken.None);

        Assert.True(resultado.Exito);
        Assert.NotNull(guardada);
        Assert.Equal(mentalEsperado, guardada.EstadoMental);
        Assert.Equal(resultadosEsperado, guardada.ResultadosEstudios);
    }

    // ---------- CU11: iniciar valoración ----------

    private IniciarValoracionMedicaHandler HandlerValoracion() =>
        new(_ingresos, _registroClinico, _expediente, _usuario, NullLogger<IniciarValoracionMedicaHandler>.Instance);

    [Fact]
    public async Task Valoracion_IngresoEgresado_DevuelveIngresoNoActivo()
    {
        CrearIngreso(EstadoIngresoUrgencias.Egresado);

        var resultado = await HandlerValoracion().Handle(new IniciarValoracionMedicaCommand(Folio), CancellationToken.None);

        Assert.Equal("INGRESO_NO_ACTIVO", resultado.CodigoError);
    }

    [Fact]
    public async Task Valoracion_YaIniciada_DiceQuienLaInicioOOtroMedico()
    {
        var conMedico = CrearIngreso();
        conMedico.Valoracion = new ValoracionMedica { MedicoNombre = "Dr. García" };

        var resultadoConMedico = await HandlerValoracion().Handle(new IniciarValoracionMedicaCommand(Folio), CancellationToken.None);

        var sinValoracion = CrearIngreso();
        Assert.Null(sinValoracion.Valoracion);
        var resultadoSinValoracion = await HandlerValoracion().Handle(new IniciarValoracionMedicaCommand(Folio), CancellationToken.None);

        Assert.Equal("VALORACION_YA_INICIADA", resultadoConMedico.CodigoError);
        Assert.Contains("Dr. García", resultadoConMedico.MensajeError);
        Assert.Equal("VALORACION_YA_INICIADA", resultadoSinValoracion.CodigoError);
        Assert.Contains("otro médico", resultadoSinValoracion.MensajeError);
    }
}
