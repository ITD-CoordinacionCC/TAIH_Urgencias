using Urgencias.Application.ModulosExternos.Contratos;

namespace Urgencias.Application.ModulosExternos;

/// <summary>
/// Contrato hacia el módulo de Expediente Clínico (equipo 9).
/// Identifica pacientes exclusivamente por UUID (Guid), nunca por CURP.
/// </summary>
public interface IExpedienteClinicoCliente
{
    /// <summary>
    /// Busca el resumen clínico del paciente por UUID (alergias, antecedentes, edad, embarazo, tipo de sangre).
    /// Devuelve null si el UUID no existe en Expediente Clínico.
    /// </summary>
    Task<ExpedientePacienteDto?> BuscarPacientePorUuidAsync(
        Guid pacienteUuid,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Atajo para CU18 (validar alergias antes de prescribir).
    /// </summary>
    Task<IReadOnlyList<string>> ObtenerAlergiasAsync(
        Guid pacienteUuid,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Resuelve el UUID provisional para CU04 (paciente no identificado) para que
    /// Banco de Sangre, Farmacia y Quirófano puedan operar sin bloquearse.
    /// </summary>
    Task<Guid> RegistrarPacienteProvisionalAsync(
        SolicitudPacienteProvisional solicitud,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Vincula en Expediente el UUID provisional con el UUID real al identificar al paciente (CU05).
    /// </summary>
    Task<bool> VincularPacienteProvisionalAsync(
        Guid pacienteUuidProvisional,
        Guid pacienteUuidReal,
        CancellationToken cancellationToken = default);
}
