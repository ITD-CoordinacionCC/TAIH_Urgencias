namespace Urgencias.Domain.Entidades;

/// <summary>
/// Egreso de urgencias (CU26). Cierra el folio y guarda el estado del envío del reporte
/// de atención a Expediente Clínico (CU29). La ClaveOrigenReporte se genera una vez y se reutiliza
/// en cada reintento, para que Expediente no duplique el documento.
/// </summary>
public sealed class EgresoUrgencias
{
    public const string EnvioPendiente = "PENDIENTE_ENVIO";
    public const string EnvioEnviado = "ENVIADO";
    public const string EnvioRechazado = "RECHAZADO";

    public Guid Id { get; init; } = Guid.NewGuid();
    public Enums.TipoEgreso Tipo { get; init; }
    public string? IndicacionesEgreso { get; init; }

    /// <summary>Unidad a la que se refiere al paciente (solo referencia a otra unidad).</summary>
    public string? UnidadDestino { get; init; }

    /// <summary>Folio de Piso (reserva) o de Quirófano (solicitud) cuando el egreso es por traslado.</summary>
    public string? FolioDestino { get; init; }

    /// <summary>Solo cuando el tipo es Defunción (EXP-8).</summary>
    public DatosDefuncion? Defuncion { get; init; }

    public string RegistradoPor { get; init; } = string.Empty;
    public string MedicoNombre { get; init; } = string.Empty;
    public Guid? PersonalUuid { get; init; }
    public DateTimeOffset FechaEgresoUtc { get; init; } = DateTimeOffset.UtcNow;

    // Envío del reporte de atención a Expediente (CU29)
    public Guid ClaveOrigenReporte { get; init; } = Guid.NewGuid();
    public string EstadoEnvioReporte { get; set; } = EnvioPendiente;
    public string? FolioDocumentoExpediente { get; set; }
    public string? MotivoRechazoReporte { get; set; }
    public DateTimeOffset? FechaUltimoEnvioUtc { get; set; }
}

/// <summary>Datos mínimos de la defunción que Urgencias informa a Expediente (EXP-8).</summary>
public sealed class DatosDefuncion
{
    public DateTimeOffset FechaHoraDefuncionUtc { get; init; }
    public string CausaDirectaCie10 { get; init; } = string.Empty;
    public string CausaDirectaDescripcion { get; init; } = string.Empty;
    public string? Observaciones { get; init; }
}
