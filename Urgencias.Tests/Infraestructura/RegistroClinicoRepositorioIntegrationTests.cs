using MongoDB.Driver;
using Urgencias.Domain.Comun;
using Urgencias.Domain.Entidades;
using Urgencias.Domain.Enums;
using Urgencias.Infrastructure.Persistencia;
using Urgencias.Infrastructure.Persistencia.Repositorios;
using Xunit;

namespace Urgencias.Tests.Infraestructura;

/// <summary>
/// RegistroClinicoRepositorio contra el MongoDB real de Docker: escrituras atómicas sobre el documento
/// del ingreso ($set con filtro de estado, $push y operador posicional "$").
/// Sin MongoDB de Docker cada prueba termina sin fallar (ver MongoDockerFixture).
/// </summary>
public sealed class RegistroClinicoRepositorioIntegrationTests : IClassFixture<MongoDockerFixture>
{
    private readonly MongoDockerFixture _mongo;

    public RegistroClinicoRepositorioIntegrationTests(MongoDockerFixture mongo)
    {
        _mongo = mongo;
    }

    private static IMongoCollection<IngresoUrgencias> Ingresos(UrgenciasMongoContext contexto) =>
        contexto.ObtenerColeccionEscritura<IngresoUrgencias>(MongoDockerFixture.ColeccionIngresos);

    private async Task<IngresoUrgencias> InsertarIngresoAsync(
        UrgenciasMongoContext contexto,
        EstadoIngresoUrgencias estado,
        GrupoSanguineo? grupo = null,
        FactorRh? factorRh = null)
    {
        var ingreso = new IngresoUrgencias
        {
            Folio = MongoDockerFixture.FolioPrueba("URG"),
            PacienteUuid = Guid.NewGuid(),
            NombrePaciente = "Paciente de prueba",
            MotivoConsulta = "Prueba de integración",
            GrupoSanguineo = grupo,
            FactorRh = factorRh,
            Estado = estado
        };

        await Ingresos(contexto).InsertOneAsync(ingreso);
        _mongo.RegistrarIngreso(ingreso.Id);
        return ingreso;
    }

    private static Task<IngresoUrgencias> LeerAsync(UrgenciasMongoContext contexto, Guid id) =>
        Ingresos(contexto).Find(i => i.Id == id).SingleAsync();

    // ---------- CU11: iniciar valoración ----------

    [Fact]
    public async Task IniciarValoracion_SoloDesdeEsperaYGuardaElTipoSanguineo()
    {
        if (_mongo.Contexto is not { } contexto)
        {
            return;
        }

        var repo = new RegistroClinicoRepositorio(contexto);
        var ingreso = await InsertarIngresoAsync(contexto, EstadoIngresoUrgencias.EnEsperaDeAtencion);
        var valoracion = new ValoracionMedica { MedicoUsuarioId = "med-prueba", MedicoNombre = "Dra. Prueba" };

        Assert.True(await repo.IniciarValoracionAsync(ingreso.Id, valoracion, GrupoSanguineo.O, FactorRh.Positivo));
        // Ya está En atención: si otro médico la inicia al mismo tiempo, no gana.
        Assert.False(await repo.IniciarValoracionAsync(ingreso.Id, valoracion, null, null));

        var guardado = await LeerAsync(contexto, ingreso.Id);
        Assert.Equal(EstadoIngresoUrgencias.EnAtencion, guardado.Estado);
        Assert.Equal("med-prueba", guardado.Valoracion?.MedicoUsuarioId);
        Assert.Equal(GrupoSanguineo.O, guardado.GrupoSanguineo);
        Assert.Equal(FactorRh.Positivo, guardado.FactorRh);
    }

    [Fact]
    public async Task IniciarValoracion_SinTipoSanguineo_ConservaElQueYaTenia()
    {
        if (_mongo.Contexto is not { } contexto)
        {
            return;
        }

        var repo = new RegistroClinicoRepositorio(contexto);
        var ingreso = await InsertarIngresoAsync(
            contexto, EstadoIngresoUrgencias.EnEsperaDeAtencion, GrupoSanguineo.A, FactorRh.Negativo);

        Assert.True(await repo.IniciarValoracionAsync(ingreso.Id, new ValoracionMedica { MedicoUsuarioId = "med-prueba" }, null, null));

        var guardado = await LeerAsync(contexto, ingreso.Id);
        Assert.Equal(GrupoSanguineo.A, guardado.GrupoSanguineo);
        Assert.Equal(FactorRh.Negativo, guardado.FactorRh);
    }

    // ---------- Registros que se agregan con $push ----------

    [Fact]
    public async Task IngresoEnAtencion_GuardaCadaRegistroEnSuLista()
    {
        if (_mongo.Contexto is not { } contexto)
        {
            return;
        }

        var repo = new RegistroClinicoRepositorio(contexto);
        var ingreso = await InsertarIngresoAsync(contexto, EstadoIngresoUrgencias.EnAtencion);

        var diagnostico = new RegistroDiagnostico
        {
            CodigoCie10 = "I21.9", DescripcionCie10 = "Infarto agudo del miocardio",
            Tipo = TipoDiagnostico.Principal, Certeza = CertezaDiagnostico.Definitivo
        };
        var maniobra = new RegistroManiobraEstabilizacion
        {
            Tipo = TipoManiobraEstabilizacion.Oxigenoterapia, InicioUtc = DateTimeOffset.UtcNow, Resultado = ResultadoManiobra.Estabilizado
        };
        var procedimiento = new RegistroProcedimiento { Tipo = TipoProcedimiento.Sutura, RegionAnatomica = "Antebrazo" };
        var nota = new NotaEvolucion { Evolucion = "Paciente estable", PlanTratamiento = "Vigilancia", Pronostico = "Bueno" };
        var administracion = new RegistroAdministracionMedicamento
        {
            Medicamento = "Ketorolaco", Dosis = 30m, Unidad = UnidadDosis.Mg,
            Via = ViaAdministracion.Intravenosa, HoraAdministracionUtc = DateTimeOffset.UtcNow
        };
        var receta = new RecetaUrgencias
        {
            Partidas = [new PartidaReceta { ClaveCuadroBasico = "010.000.0104.00", Descripcion = "Paracetamol", Cantidad = 9 }]
        };
        var imagen = new SolicitudEstudioImagenRegistro { Estudio = "RADIOGRAFIA", Prioridad = "URGENTE" };
        var consentimiento = new ConsentimientoInformado
        {
            ClaveProcedimiento = "SUTURA", Otorgante = OtorganteConsentimiento.Paciente,
            NombreOtorgante = "Paciente de prueba", Testigo1 = "Testigo Uno", Testigo2 = "Testigo Dos", Aceptado = true
        };

        Assert.True(await repo.AgregarDiagnosticoAsync(ingreso.Id, diagnostico));
        Assert.True(await repo.AgregarManiobraAsync(ingreso.Id, maniobra));
        Assert.True(await repo.AgregarProcedimientoAsync(ingreso.Id, procedimiento));
        Assert.True(await repo.AgregarNotaEvolucionAsync(ingreso.Id, nota));
        Assert.True(await repo.AgregarAdministracionMedicamentoAsync(ingreso.Id, administracion));
        Assert.True(await repo.AgregarRecetaAsync(ingreso.Id, receta));
        Assert.True(await repo.AgregarSolicitudImagenAsync(ingreso.Id, imagen));
        Assert.True(await repo.AgregarConsentimientoInformadoAsync(ingreso.Id, consentimiento));

        var guardado = await LeerAsync(contexto, ingreso.Id);
        Assert.Equal(diagnostico.Id, Assert.Single(guardado.Diagnosticos).Id);
        Assert.Equal(maniobra.Id, Assert.Single(guardado.Maniobras).Id);
        Assert.Equal(procedimiento.Id, Assert.Single(guardado.Procedimientos).Id);
        Assert.Equal(nota.Id, Assert.Single(guardado.NotasEvolucion).Id);
        Assert.Equal(30m, Assert.Single(guardado.AdministracionesMedicamento).Dosis);
        Assert.Equal(receta.Id, Assert.Single(guardado.Recetas).Id);
        Assert.Equal(imagen.Id, Assert.Single(guardado.SolicitudesImagen).Id);
        Assert.Equal(consentimiento.Id, Assert.Single(guardado.ConsentimientosInformados).Id);
    }

    [Fact]
    public async Task IngresoEgresado_NoAceptaRegistrosNuevos()
    {
        if (_mongo.Contexto is not { } contexto)
        {
            return;
        }

        var repo = new RegistroClinicoRepositorio(contexto);
        var ingreso = await InsertarIngresoAsync(contexto, EstadoIngresoUrgencias.Egresado);

        Assert.False(await repo.AgregarDiagnosticoAsync(ingreso.Id, new RegistroDiagnostico()));
        Assert.False(await repo.AgregarManiobraAsync(ingreso.Id, new RegistroManiobraEstabilizacion()));
        Assert.False(await repo.AgregarProcedimientoAsync(ingreso.Id, new RegistroProcedimiento()));
        Assert.False(await repo.AgregarNotaEvolucionAsync(ingreso.Id, new NotaEvolucion()));
        Assert.False(await repo.RegistrarNotaInicialAsync(ingreso.Id, new NotaInicialUrgencias()));
        Assert.False(await repo.AgregarSolicitudSangreAsync(ingreso.Id, new SolicitudSangreEstabilizacion()));
        Assert.False(await repo.AgregarAdministracionMedicamentoAsync(ingreso.Id, new RegistroAdministracionMedicamento()));
        Assert.False(await repo.AgregarRecetaAsync(ingreso.Id, new RecetaUrgencias()));
        Assert.False(await repo.AgregarSolicitudImagenAsync(ingreso.Id, new SolicitudEstudioImagenRegistro()));
        Assert.False(await repo.AgregarConsentimientoInformadoAsync(ingreso.Id, new ConsentimientoInformado()));
        Assert.False(await repo.RegistrarEgresoAsync(ingreso.Id, new EgresoUrgencias()));

        var guardado = await LeerAsync(contexto, ingreso.Id);
        Assert.Empty(guardado.Diagnosticos);
        Assert.Empty(guardado.Recetas);
        Assert.Null(guardado.NotaInicial);
    }

    [Fact]
    public async Task NotaEvolucionYProcedimiento_RequierenPacienteEnAtencion()
    {
        if (_mongo.Contexto is not { } contexto)
        {
            return;
        }

        var repo = new RegistroClinicoRepositorio(contexto);
        var ingreso = await InsertarIngresoAsync(contexto, EstadoIngresoUrgencias.EnEsperaDeAtencion);

        Assert.False(await repo.AgregarNotaEvolucionAsync(ingreso.Id, new NotaEvolucion()));
        Assert.False(await repo.AgregarProcedimientoAsync(ingreso.Id, new RegistroProcedimiento()));
        Assert.False(await repo.RegistrarNotaInicialAsync(ingreso.Id, new NotaInicialUrgencias()));
    }

    // ---------- CU12: nota inicial ----------

    [Fact]
    public async Task NotaInicial_SoloSeGuardaUnaVez()
    {
        if (_mongo.Contexto is not { } contexto)
        {
            return;
        }

        var repo = new RegistroClinicoRepositorio(contexto);
        var ingreso = await InsertarIngresoAsync(contexto, EstadoIngresoUrgencias.EnAtencion);
        var primera = new NotaInicialUrgencias { ResumenInterrogatorio = "Primera", PlanTratamiento = "Plan", Pronostico = "Bueno" };

        Assert.True(await repo.RegistrarNotaInicialAsync(ingreso.Id, primera));
        // Dos médicos al mismo tiempo: la segunda no sobrescribe.
        Assert.False(await repo.RegistrarNotaInicialAsync(ingreso.Id, new NotaInicialUrgencias { ResumenInterrogatorio = "Segunda" }));

        var guardado = await LeerAsync(contexto, ingreso.Id);
        Assert.Equal(primera.Id, guardado.NotaInicial?.Id);
    }

    // ---------- Egreso y envío del reporte ----------

    [Fact]
    public async Task Egreso_UnaSolaVezYDespuesActualizaElEnvioDelReporte()
    {
        if (_mongo.Contexto is not { } contexto)
        {
            return;
        }

        var repo = new RegistroClinicoRepositorio(contexto);
        var ingreso = await InsertarIngresoAsync(contexto, EstadoIngresoUrgencias.EnAtencion);

        // Sin egreso todavía no hay reporte que actualizar.
        Assert.False(await repo.ActualizarEnvioReporteAsync(ingreso.Id, "ENVIADO", "DOC-1", null, DateTimeOffset.UtcNow));

        Assert.True(await repo.RegistrarEgresoAsync(ingreso.Id, new EgresoUrgencias { Tipo = TipoEgreso.AltaDomicilio }));
        Assert.False(await repo.RegistrarEgresoAsync(ingreso.Id, new EgresoUrgencias { Tipo = TipoEgreso.AltaVoluntaria }));
        Assert.True(await repo.ActualizarEnvioReporteAsync(ingreso.Id, "ENVIADO", "DOC-PRUEBA-1", null, DateTimeOffset.UtcNow));

        var guardado = await LeerAsync(contexto, ingreso.Id);
        Assert.Equal(EstadoIngresoUrgencias.Egresado, guardado.Estado);
        var egreso = guardado.Egreso;
        Assert.NotNull(egreso);
        Assert.Equal(TipoEgreso.AltaDomicilio, egreso.Tipo);
        Assert.Equal("ENVIADO", egreso.EstadoEnvioReporte);
        Assert.Equal("DOC-PRUEBA-1", egreso.FolioDocumentoExpediente);
        Assert.NotNull(egreso.FechaUltimoEnvioUtc);
    }

    // ---------- CU15: sangre (operador posicional) ----------

    [Fact]
    public async Task SolicitudesSangre_SoloCambiaLaSolicitudIndicada()
    {
        if (_mongo.Contexto is not { } contexto)
        {
            return;
        }

        var repo = new RegistroClinicoRepositorio(contexto);
        var ingreso = await InsertarIngresoAsync(contexto, EstadoIngresoUrgencias.EnAtencion);
        var eritrocitos = new SolicitudSangreEstabilizacion
        {
            Componente = ComponenteSanguineo.Eritrocitos, Prioridad = PrioridadSangre.Urgente, Solicitadas = 2
        };
        var plaquetas = new SolicitudSangreEstabilizacion
        {
            Componente = ComponenteSanguineo.Plaquetas, Prioridad = PrioridadSangre.Normal, Solicitadas = 1
        };
        var uidAdicional = Guid.NewGuid();

        Assert.True(await repo.AgregarSolicitudSangreAsync(ingreso.Id, eritrocitos));
        Assert.True(await repo.AgregarSolicitudSangreAsync(ingreso.Id, plaquetas));
        Assert.True(await repo.ConfirmarEnvioSolicitudSangreAsync(
            ingreso.Id, eritrocitos.Id, "BS-PRUEBA-1", CodigosBancoSangre.EstadoRecibida));
        Assert.True(await repo.RegistrarAdicionalSangreAsync(
            ingreso.Id, eritrocitos.Id, uidAdicional, 2, CodigosBancoSangre.EstadoEnAtencion));
        Assert.True(await repo.ActualizarEstadoSolicitudSangreAsync(
            ingreso.Id, eritrocitos.Id, CodigosBancoSangre.EstadoEntregada, 4, DateTimeOffset.UtcNow));
        Assert.False(await repo.ConfirmarEnvioSolicitudSangreAsync(
            ingreso.Id, Guid.NewGuid(), "BS-PRUEBA-X", CodigosBancoSangre.EstadoRecibida));

        var guardado = await LeerAsync(contexto, ingreso.Id);
        var eritrocitosGuardada = Assert.Single(guardado.SolicitudesSangre, s => s.Id == eritrocitos.Id);
        Assert.Equal("BS-PRUEBA-1", eritrocitosGuardada.FolioBancoSangre);
        Assert.Equal(CodigosBancoSangre.EstadoEntregada, eritrocitosGuardada.EstadoBanco);
        Assert.Equal(4, eritrocitosGuardada.Solicitadas);
        Assert.Equal(4, eritrocitosGuardada.Entregadas);
        Assert.Contains(uidAdicional, eritrocitosGuardada.UidsAdicionales);
        Assert.NotNull(eritrocitosGuardada.FechaUltimaConsultaUtc);

        // La otra solicitud del mismo ingreso no se tocó.
        var plaquetasGuardada = Assert.Single(guardado.SolicitudesSangre, s => s.Id == plaquetas.Id);
        Assert.Null(plaquetasGuardada.FolioBancoSangre);
        Assert.Equal(CodigosBancoSangre.EstadoPendienteEnvio, plaquetasGuardada.EstadoBanco);
        Assert.Equal(1, plaquetasGuardada.Solicitadas);
    }

    // ---------- CU19: receta ----------

    [Fact]
    public async Task Receta_GuardaElEstadoYElSurtidoDeFarmacia()
    {
        if (_mongo.Contexto is not { } contexto)
        {
            return;
        }

        var repo = new RegistroClinicoRepositorio(contexto);
        var ingreso = await InsertarIngresoAsync(contexto, EstadoIngresoUrgencias.EnAtencion);
        var receta = new RecetaUrgencias
        {
            Partidas = [new PartidaReceta { ClaveCuadroBasico = "010.000.0104.00", Descripcion = "Paracetamol", Cantidad = 9 }]
        };
        PartidaSurtida[] surtido = [new PartidaSurtida { ClaveCuadroBasico = "010.000.0104.00", Solicitada = 9, Surtida = 6 }];

        Assert.True(await repo.AgregarRecetaAsync(ingreso.Id, receta));
        Assert.True(await repo.ActualizarEstadoRecetaAsync(
            ingreso.Id, receta.Id, "FAR-PRUEBA-1", CodigosFarmacia.EstadoParcialConVale, "Vale por 3", surtido, DateTimeOffset.UtcNow));
        Assert.False(await repo.ActualizarEstadoRecetaAsync(
            ingreso.Id, Guid.NewGuid(), null, CodigosFarmacia.EstadoRechazada, null, [], DateTimeOffset.UtcNow));

        var guardada = Assert.Single((await LeerAsync(contexto, ingreso.Id)).Recetas);
        Assert.Equal("FAR-PRUEBA-1", guardada.FolioFarmacia);
        Assert.Equal(CodigosFarmacia.EstadoParcialConVale, guardada.EstadoFarmacia);
        Assert.Equal("Vale por 3", guardada.MensajeFarmacia);
        Assert.Equal(6, Assert.Single(guardada.Surtido).Surtida);
    }

    // ---------- CU22: estudio de imagen ----------

    [Fact]
    public async Task SolicitudImagen_ConservaElFolioSiNoLlegaUnoNuevo()
    {
        if (_mongo.Contexto is not { } contexto)
        {
            return;
        }

        var repo = new RegistroClinicoRepositorio(contexto);
        var ingreso = await InsertarIngresoAsync(contexto, EstadoIngresoUrgencias.EnAtencion);
        var solicitud = new SolicitudEstudioImagenRegistro { Estudio = "TOMOGRAFIA", Prioridad = "URGENTE" };

        Assert.True(await repo.AgregarSolicitudImagenAsync(ingreso.Id, solicitud));
        Assert.True(await repo.ActualizarEstadoSolicitudImagenAsync(
            ingreso.Id, solicitud.Id, "IMG-PRUEBA-1", CodigosImagenologia.EstadoProgramada, null, DateTimeOffset.UtcNow));
        Assert.True(await repo.ActualizarEstadoSolicitudImagenAsync(
            ingreso.Id, solicitud.Id, null, CodigosImagenologia.EstadoInformada, "Sin hallazgos agudos", DateTimeOffset.UtcNow));
        Assert.False(await repo.ActualizarEstadoSolicitudImagenAsync(
            ingreso.Id, Guid.NewGuid(), null, CodigosImagenologia.EstadoCancelada, null, DateTimeOffset.UtcNow));

        var guardada = Assert.Single((await LeerAsync(contexto, ingreso.Id)).SolicitudesImagen);
        Assert.Equal("IMG-PRUEBA-1", guardada.FolioImagenologia);
        Assert.Equal(CodigosImagenologia.EstadoInformada, guardada.EstadoImagenologia);
        Assert.Equal("Sin hallazgos agudos", guardada.Resultado);
    }
}
