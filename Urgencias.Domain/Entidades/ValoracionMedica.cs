namespace Urgencias.Domain.Entidades;

/// <summary>
/// Inicio de la valoración médica de un ingreso (CU11): quién la inició y cuándo.
/// </summary>
public sealed class ValoracionMedica
{
    public string MedicoUsuarioId { get; init; } = string.Empty;

    /// <summary>UUID del médico (claim "personalUuid" del token), según CONTRATO-HOSPITAL.md.</summary>
    public Guid? MedicoPersonalUuid { get; init; }

    public string MedicoNombre { get; init; } = string.Empty;
    public DateTimeOffset FechaInicioUtc { get; init; } = DateTimeOffset.UtcNow;

    /// <summary>False si Expediente Clínico no respondió al iniciar la valoración.</summary>
    public bool AntecedentesConsultados { get; init; }
}