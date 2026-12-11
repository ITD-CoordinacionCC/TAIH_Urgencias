using Urgencias.Domain.Comun;
using Urgencias.Domain.Enums;

namespace Urgencias.Domain.Entidades;

/// <summary>
/// Referencia de paciente recibida desde otro módulo (Consulta Externa, CU30).
/// El paciente NO se ingresa automáticamente: permanece en la bandeja de referencias
/// hasta que Recepción ejecute CU02 y CU03.
/// </summary>
public sealed class ReferenciaExterna
{
    public Guid Id { get; init; } = Guid.NewGuid();

    /// <summary>Folio asignado por Urgencias con formato URG-REF-...</summary>
    public string FolioSolicitud { get; init; } = string.Empty;

    /// <summary>Código del módulo emisor (ej. "CE" para Consulta Externa).</summary>
    public string ModuloOrigen { get; init; } = string.Empty;

    /// <summary>Folio de referencia enviado por el módulo origen (clave de idempotencia junto con ModuloOrigen).</summary>
    public string FolioReferencia { get; init; } = string.Empty;

    public Guid PacienteUuid { get; init; }
    public string Motivo { get; init; } = string.Empty;
    public string? Diagnostico { get; init; }

    /// <summary>Código CIE-10 del diagnóstico cuando Consulta Externa lo manda como objeto { codigoCie10, descripcion }.</summary>
    public string? DiagnosticoCie10 { get; init; }
    public string Prioridad { get; init; } = "NORMAL";

    /// <summary>UUID del médico que refiere (personalUuid del token / payload).</summary>
    public Guid? MedicoRefiereUuid { get; init; }

    public EstadoReferenciaExterna Estado { get; set; } = EstadoReferenciaExterna.SOLICITADA;
    public string? ObservacionesRecepcion { get; set; }
    public string? FolioIngresoAsociado { get; set; }

    /// <summary>Fecha en hora local sin zona (regla CONTRATO-HOSPITAL.md).</summary>
    public DateTime FechaRecepcionLocal { get; init; } = FechaHoraLocal.Ahora();
    public DateTime? FechaActualizacionLocal { get; set; }
}
