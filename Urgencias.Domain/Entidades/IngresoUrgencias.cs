using Urgencias.Domain.Enums;

namespace Urgencias.Domain.Entidades;

/// <summary>
/// Agregado raíz de una atención en el módulo de Urgencias (folio).
/// Centraliza los datos de recepción (CU03–CU05), triage (CU07–CU10) y referencia clínica
/// requerida por otros módulos (edad y embarazo para CU24 Quirófano; UidTriageActual para Banco de Sangre).
/// </summary>
public sealed class IngresoUrgencias
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string Folio { get; init; } = string.Empty;

    /// <summary>UUID del paciente (real o provisional en CU04 hasta vincularse en CU05).</summary>
    public Guid PacienteUuid { get; set; }

    /// <summary>Conserva el UUID provisional original tras la vinculación de CU05 para auditoría.</summary>
    public Guid? PacienteUuidProvisional { get; set; }

    public bool EsNoIdentificado { get; set; }
    public string NombrePaciente { get; set; } = string.Empty;

    /// <summary>Edad y embarazo obtenidos de Expediente Clínico (necesarios para CU24 Quirófano).</summary>
    public int? EdadPacienteAnios { get; set; }
    public bool? EstaEmbarazada { get; set; }

    /// <summary>Grupo y factor Rh obtenidos de Expediente Clínico si están disponibles (CU11).</summary>
    public GrupoSanguineo? GrupoSanguineo { get; set; }
    public FactorRh? FactorRh { get; set; }

    /// <summary>Descripción física utilizada cuando el paciente ingresa como no identificado (CU04).</summary>
    public string? DescripcionFisica { get; set; }

    public DateTimeOffset HoraLlegadaUtc { get; init; } = DateTimeOffset.UtcNow;
    public string MotivoConsulta { get; set; } = string.Empty;
    public FormaLlegada FormaLlegada { get; init; }
    public TipoDerechohabiente TipoDerechohabiente { get; set; }

    // Datos del responsable del paciente (si es null, se notifica a Trabajo Social vía CU06)
    public string? ResponsableNombre { get; set; }
    public string? ResponsableTelefono { get; set; }
    public string? ResponsableParentesco { get; set; }

    // Estado y triage (CU07–CU10)
    public EstadoIngresoUrgencias Estado { get; set; } = EstadoIngresoUrgencias.EnEsperaDeTriage;
    public bool EstaActivo => Estado != EstadoIngresoUrgencias.Egresado;

    public PrioridadTriage? PrioridadActual { get; set; }

    /// <summary>UUID de la clasificación de triage vigente (requerido por Banco de Sangre como uidTriage).</summary>
    public Guid? UidTriageActual { get; set; }
    public bool AlertaRojaActiva { get; set; }

    /// <summary>Historial de signos vitales registrados durante la atención (CU07).</summary>
    public List<RegistroSignosVitales> SignosVitales { get; init; } = [];

    /// <summary>Historial completo de clasificaciones y reclasificaciones de triage (CU08).</summary>
    public List<RegistroClasificacionTriage> HistorialTriage { get; init; } = [];
    
    // Valoración médica y diagnósticos (CU11 y CU13)
    /// <summary>Inicio de la valoración médica (CU11). Null mientras nadie la inicie.</summary>
    public ValoracionMedica? Valoracion { get; set; }

    /// <summary>Diagnósticos con el código CIE-10 en campo aparte (CU13). Quirófano los pide en CU24.</summary>
    public List<RegistroDiagnostico> Diagnosticos { get; init; } = [];
    
    // Nota inicial, estabilización y procedimientos (CU12, CU14 y CU17)
    /// <summary>Nota inicial de urgencias (CU12). Solo hay una por ingreso y no se modifica.</summary>
    public NotaInicialUrgencias? NotaInicial { get; set; }

    /// <summary>Notas de evolución (CU27), en orden de registro. Ninguna se modifica.</summary>
    public List<NotaEvolucion> NotasEvolucion { get; init; } = [];

    /// <summary>Egreso (CU26) y estado del envío del reporte a Expediente (CU29). Null mientras siga activo.</summary>
    public EgresoUrgencias? Egreso { get; set; }

    /// <summary>Traslado solicitado a Piso Hospitalario o Quirófano (excluyentes y único por ingreso).</summary>
    public SolicitudTrasladoUrgencias? TrasladoSolicitado { get; set; }

    /// <summary>Maniobras de estabilización (CU14).</summary>
    public List<RegistroManiobraEstabilizacion> Maniobras { get; init; } = [];

    /// <summary>Procedimientos médicos realizados (CU17).</summary>
    public List<RegistroProcedimiento> Procedimientos { get; init; } = [];

    /// <summary>Sangre de estabilización pedida a Banco de Sangre (CU15). CU24 la informa a Quirófano.</summary>
    public List<SolicitudSangreEstabilizacion> SolicitudesSangre { get; init; } = [];

    /// <summary>Medicamentos administrados por Enfermería (CU20).</summary>
    public List<RegistroAdministracionMedicamento> AdministracionesMedicamento { get; init; } = [];

    /// <summary>Recetas prescritas y enviadas a Farmacia (CU19).</summary>
    public List<RecetaUrgencias> Recetas { get; init; } = [];

    /// <summary>Estudios pedidos a Imagenología (CU22). CU23 consulta su estado.</summary>
    public List<SolicitudEstudioImagenRegistro> SolicitudesImagen { get; init; } = [];

    /// <summary>Consentimientos informados para procedimientos de Quirófano (CU16).</summary>
    public List<ConsentimientoInformado> ConsentimientosInformados { get; init; } = [];

    // Consultorio asignado (CU08 Reanimación / CU09)
    public string? ConsultorioAsignadoId { get; set; }
    public string? ConsultorioAsignadoNombre { get; set; }
    public string? MedicoAsignadoId { get; set; }
    public string? MedicoAsignadoNombre { get; set; }

    // Trazabilidad de recepción
    public Guid? ValidacionDerechohabienciaId { get; set; }
    public string? FolioNotificacionTrabajoSocial { get; set; }
    public string RegistradoPor { get; init; } = string.Empty;
    public DateTimeOffset FechaCreacionUtc { get; init; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? FechaVinculacionUtc { get; set; }
}
