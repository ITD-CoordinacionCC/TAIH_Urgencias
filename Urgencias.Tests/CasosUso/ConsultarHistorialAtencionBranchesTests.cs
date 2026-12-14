using NSubstitute;
using Urgencias.Application.CasosUso.Atencion.ConsultarHistorialAtencion;
using Urgencias.Application.Repositorios;
using Urgencias.Domain.Entidades;
using Urgencias.Domain.Enums;
using Xunit;

namespace Urgencias.Tests.CasosUso;

/// <summary>Cobertura de todas las ramas de ConsultarHistorialAtencionHandler (ingreso completo vs. mínimo y variaciones de egreso/eventos).</summary>
public sealed class ConsultarHistorialAtencionBranchesTests
{
    [Fact]
    public async Task Handle_FolioNoEncontrado_DevuelveFallo()
    {
        var repo = Substitute.For<IIngresoUrgenciasRepositorio>();
        var handler = new ConsultarHistorialAtencionHandler(repo);

        var res = await handler.Handle(new ConsultarHistorialAtencionQuery(" URG-404 "), CancellationToken.None);

        Assert.False(res.Exito);
        Assert.Equal("FOLIO_NO_ENCONTRADO", res.CodigoError);
    }

    [Fact]
    public async Task Handle_IngresoCompletoConTodasLasVariantesDeEventos_ArmaLineaDeTiempoCompleta()
    {
        var baseUtc = new DateTimeOffset(2026, 12, 12, 10, 0, 0, TimeSpan.Zero);
        var ingreso = new IngresoUrgencias
        {
            Folio = "URG-HIST-1",
            PacienteUuid = Guid.NewGuid(),
            NombrePaciente = "Juan Pérez",
            EsNoIdentificado = false,
            EdadPacienteAnios = 55,
            MotivoConsulta = "Dolor torácico",
            FormaLlegada = FormaLlegada.Ambulancia,
            Estado = EstadoIngresoUrgencias.Egresado,
            PrioridadActual = PrioridadTriage.Rojo,
            ConsultorioAsignadoNombre = "Reanimación",
            MedicoAsignadoNombre = "Dra. López",
            HoraLlegadaUtc = baseUtc,
            RegistradoPor = "Rec 1",
            SignosVitales =
            [
                new RegistroSignosVitales
                {
                    PresionSistolicaMmHg = 120, PresionDiastolicaMmHg = 80, FrecuenciaCardiacaLpm = 88,
                    FrecuenciaRespiratoriaRpm = 18, TemperaturaCelsius = 36.8m, SaturacionOxigenoPorcentaje = 97,
                    GlucosaMgDl = 110, EscalaDolorEva = 5, EscalaGlasgow = 15, RegistradoPor = "Enf 1",
                    FechaRegistroUtc = baseUtc.AddMinutes(5)
                },
                new RegistroSignosVitales
                {
                    PresionSistolicaMmHg = 115, PresionDiastolicaMmHg = 75, FrecuenciaCardiacaLpm = 82,
                    FrecuenciaRespiratoriaRpm = 16, TemperaturaCelsius = 36.6m, SaturacionOxigenoPorcentaje = 98,
                    GlucosaMgDl = null, EscalaDolorEva = 3, EscalaGlasgow = 15, RegistradoPor = "Enf 2",
                    FechaRegistroUtc = baseUtc.AddMinutes(10)
                }
            ],
            HistorialTriage =
            [
                new RegistroClasificacionTriage
                {
                    Prioridad = PrioridadTriage.Amarillo, PrioridadAnterior = null, ActivoAlertaRoja = false,
                    Justificacion = "Estable", ClasificadoPor = "Enf 1", FechaClasificacionUtc = baseUtc.AddMinutes(6)
                },
                new RegistroClasificacionTriage
                {
                    Prioridad = PrioridadTriage.Rojo, PrioridadAnterior = PrioridadTriage.Amarillo, ActivoAlertaRoja = true,
                    Justificacion = "Desaturación", ClasificadoPor = "Enf 2", FechaClasificacionUtc = baseUtc.AddMinutes(12)
                }
            ],
            Valoracion = new ValoracionMedica
            {
                MedicoNombre = "Dra. López", AntecedentesConsultados = true, FechaInicioUtc = baseUtc.AddMinutes(15)
            },
            Diagnosticos =
            [
                new RegistroDiagnostico
                {
                    CodigoCie10 = "I21.9", DescripcionCie10 = "Infarto", Tipo = TipoDiagnostico.Principal,
                    Certeza = CertezaDiagnostico.Definitivo, RegistradoPor = "Dra. López", FechaRegistroUtc = baseUtc.AddMinutes(20)
                },
                new RegistroDiagnostico
                {
                    CodigoCie10 = "I10", DescripcionCie10 = "HTA", Tipo = TipoDiagnostico.Secundario,
                    Certeza = CertezaDiagnostico.Presuntivo, RegistradoPor = "Dra. López", FechaRegistroUtc = baseUtc.AddMinutes(21)
                }
            ],
            NotaInicial = new NotaInicialUrgencias
            {
                PlanTratamiento = "Monitoreo", Pronostico = "Reservado", MedicoNombre = "Dra. López",
                FechaRegistroUtc = baseUtc.AddMinutes(25)
            },
            NotasEvolucion =
            [
                new NotaEvolucion
                {
                    Evolucion = "Mejoría", PlanTratamiento = "Continuar", Pronostico = "Estable", MedicoNombre = "Dra. López",
                    FechaRegistroUtc = baseUtc.AddMinutes(30)
                }
            ],
            Maniobras =
            [
                new RegistroManiobraEstabilizacion
                {
                    Tipo = TipoManiobraEstabilizacion.ReanimacionCardiopulmonar, CodigoActivado = CodigoActivado.CodigoInfarto,
                    Resultado = ResultadoManiobra.Estabilizado, RegistradoPor = "Dra. López", FechaRegistroUtc = baseUtc.AddMinutes(35)
                },
                new RegistroManiobraEstabilizacion
                {
                    Tipo = TipoManiobraEstabilizacion.Oxigenoterapia, CodigoActivado = CodigoActivado.Ninguno,
                    Resultado = ResultadoManiobra.SinRespuesta, RegistradoPor = "Enf 1", FechaRegistroUtc = baseUtc.AddMinutes(36)
                }
            ],
            Procedimientos =
            [
                new RegistroProcedimiento
                {
                    Tipo = TipoProcedimiento.Otro, Descripcion = "Drenaje pleural", RegionAnatomica = "Tórax",
                    RegistradoPor = "Dra. López", FechaRegistroUtc = baseUtc.AddMinutes(40)
                },
                new RegistroProcedimiento
                {
                    Tipo = TipoProcedimiento.Otro, Descripcion = "  ", RegionAnatomica = "Brazo",
                    RegistradoPor = "Dra. López", FechaRegistroUtc = baseUtc.AddMinutes(41)
                },
                new RegistroProcedimiento
                {
                    Tipo = TipoProcedimiento.Sutura, Descripcion = "Sutura simple", RegionAnatomica = "Mano",
                    RegistradoPor = "Dra. López", FechaRegistroUtc = baseUtc.AddMinutes(42)
                }
            ],
            SolicitudesSangre =
            [
                new SolicitudSangreEstabilizacion
                {
                    Componente = ComponenteSanguineo.Eritrocitos, Solicitadas = 2, Entregadas = 1,
                    EstadoBanco = "RESERVADA", FolioBancoSangre = "BS-001", SolicitadoPor = "Dra. López",
                    FechaSolicitudUtc = baseUtc.AddMinutes(45)
                },
                new SolicitudSangreEstabilizacion
                {
                    Componente = ComponenteSanguineo.Plaquetas, Solicitadas = 1, Entregadas = 0,
                    EstadoBanco = "PENDIENTE_ENVIO", FolioBancoSangre = null, SolicitadoPor = "Dra. López",
                    FechaSolicitudUtc = baseUtc.AddMinutes(46)
                }
            ],
            AdministracionesMedicamento =
            [
                new RegistroAdministracionMedicamento
                {
                    Medicamento = "Epinefrina", ClaveCuadroBasico = "010000061100", Dosis = 1.5m,
                    Unidad = UnidadDosis.Mg, Via = ViaAdministracion.Intravenosa,
                    HoraAdministracionUtc = baseUtc.AddMinutes(47), Observaciones = "Sin reacción",
                    RegistradoPor = "Enf 1"
                },
                new RegistroAdministracionMedicamento
                {
                    Medicamento = "Paracetamol", ClaveCuadroBasico = null, Dosis = 500m,
                    Unidad = UnidadDosis.Mg, Via = ViaAdministracion.Oral,
                    HoraAdministracionUtc = baseUtc.AddMinutes(48), Observaciones = null,
                    RegistradoPor = "Enf 2"
                }
            ],
            Egreso = new EgresoUrgencias
            {
                Tipo = TipoEgreso.Defuncion,
                Defuncion = new DatosDefuncion
                {
                    FechaHoraDefuncionUtc = baseUtc.AddMinutes(50),
                    CausaDirectaCie10 = "I46.9",
                    CausaDirectaDescripcion = "Paro cardiaco"
                },
                EstadoEnvioReporte = EgresoUrgencias.EnvioEnviado,
                MedicoNombre = "Dra. López",
                FechaEgresoUtc = baseUtc.AddMinutes(55)
            }
        };

        var repo = Substitute.For<IIngresoUrgenciasRepositorio>();
        repo.ObtenerPorFolioLecturaAsync("URG-HIST-1", Arg.Any<CancellationToken>()).Returns(ingreso);
        var handler = new ConsultarHistorialAtencionHandler(repo);

        var res = await handler.Handle(new ConsultarHistorialAtencionQuery(" URG-HIST-1 "), CancellationToken.None);

        Assert.True(res.Exito);
        Assert.Equal(20, res.Valor!.Eventos.Count);
        Assert.Contains(res.Valor.Eventos, e => e.Detalle!.Contains("Glucosa 110"));
        Assert.Contains(res.Valor.Eventos, e => e.Detalle!.Contains("ALERTA ROJA"));
        Assert.Contains(res.Valor.Eventos, e => e.Titulo == "Procedimiento: Drenaje pleural");
        Assert.Contains(res.Valor.Eventos, e => e.Tipo == ConsultarHistorialAtencionHandler.EventoMedicamento && e.Detalle!.Contains("Clave 010000061100") && e.Detalle.Contains("Sin reacción"));
        Assert.Contains(res.Valor.Eventos, e => e.Tipo == ConsultarHistorialAtencionHandler.EventoMedicamento && e.Titulo == "Medicamento: Paracetamol" && !e.Detalle!.Contains("Clave"));
        Assert.Contains(res.Valor.Eventos, e => e.Detalle!.Contains("Defunción"));
    }

    [Fact]
    public void ArmarEventos_CubreNoIdentificadoValoracionSinAntecedentesYFallbacksDeEgreso()
    {
        var baseUtc = new DateTimeOffset(2026, 12, 12, 12, 0, 0, TimeSpan.Zero);

        var ingresoMinimo = new IngresoUrgencias
        {
            Folio = "URG-MIN",
            EsNoIdentificado = true,
            MotivoConsulta = "Inconsciente",
            FormaLlegada = FormaLlegada.Ambulancia,
            HoraLlegadaUtc = baseUtc,
            Valoracion = new ValoracionMedica { MedicoNombre = "Dr. X", AntecedentesConsultados = false, FechaInicioUtc = baseUtc.AddMinutes(1) },
            Egreso = new EgresoUrgencias { Tipo = TipoEgreso.AltaDomicilio, IndicacionesEgreso = "Reposo", FechaEgresoUtc = baseUtc.AddMinutes(10) }
        };
        var evMin = ConsultarHistorialAtencionHandler.ArmarEventos(ingresoMinimo);
        Assert.Contains(evMin, e => e.Titulo.Contains("no identificado"));
        Assert.Contains(evMin, e => e.Detalle!.Contains("Expediente Clínico no respondió"));
        Assert.Contains(evMin, e => e.Detalle!.Contains("Reposo"));

        var conFolioDestino = new IngresoUrgencias
        {
            Folio = "URG-FD",
            HoraLlegadaUtc = baseUtc,
            Egreso = new EgresoUrgencias { Tipo = TipoEgreso.ReferenciaOtraUnidad, FolioDestino = "TRAS-01", FechaEgresoUtc = baseUtc.AddMinutes(5) }
        };
        Assert.Contains(ConsultarHistorialAtencionHandler.ArmarEventos(conFolioDestino), e => e.Detalle!.Contains("TRAS-01"));

        var conUnidad = new IngresoUrgencias
        {
            Folio = "URG-UN",
            HoraLlegadaUtc = baseUtc,
            TrasladoSolicitado = new SolicitudTrasladoUrgencias
            {
                Destino = DepartamentoExterno.PisoHospitalario,
                FolioSolicitudExterna = null,
                Estado = "PENDIENTE_ENVIO",
                Pendiente = true,
                SolicitadoPor = "Dr. Piso",
                FechaSolicitudUtc = baseUtc.AddMinutes(3)
            },
            Egreso = new EgresoUrgencias { Tipo = TipoEgreso.ReferenciaOtraUnidad, UnidadDestino = "HGZ 1", FechaEgresoUtc = baseUtc.AddMinutes(5) }
        };
        var evUnidad = ConsultarHistorialAtencionHandler.ArmarEventos(conUnidad);
        Assert.Contains(evUnidad, e => e.Detalle!.Contains("HGZ 1"));
        Assert.Contains(evUnidad, e => e.Tipo == ConsultarHistorialAtencionHandler.EventoTraslado && e.Titulo == "Traslado a Piso Hospitalario" && e.Detalle == "PENDIENTE_ENVIO");

        var conQuirofano = new IngresoUrgencias
        {
            Folio = "URG-QX",
            HoraLlegadaUtc = baseUtc,
            TrasladoSolicitado = new SolicitudTrasladoUrgencias
            {
                Destino = DepartamentoExterno.Quirofano,
                FolioSolicitudExterna = "QX-SOL-2026-000001",
                Estado = "SOLICITADA",
                Pendiente = false,
                SolicitadoPor = "Dr. Qx",
                FechaSolicitudUtc = baseUtc.AddMinutes(4)
            }
        };
        Assert.Contains(ConsultarHistorialAtencionHandler.ArmarEventos(conQuirofano),
            e => e.Tipo == ConsultarHistorialAtencionHandler.EventoTraslado &&
                 e.Titulo == "Solicitud de cirugía a Quirófano" &&
                 e.Detalle == "SOLICITADA · QX-SOL-2026-000001");
    }
}
