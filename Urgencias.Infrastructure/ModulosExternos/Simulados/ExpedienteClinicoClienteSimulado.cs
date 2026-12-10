using Urgencias.Application.ModulosExternos;
using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Domain.Enums;

namespace Urgencias.Infrastructure.ModulosExternos.Simulados;

/// <summary>
/// SIMULADO SIN ESTADO del módulo de Expediente Clínico (equipo 9).
/// Funciona idéntico con múltiples réplicas de la API porque no guarda estado en memoria.
///
/// Reglas deterministas para facilitar pruebas de CU03, CU04, CU05, CU11, CU18 y CU24:
/// - UUID que inicia con "00000000-" -> null (no existe en Expediente)
/// - UUID que inicia con "22222222-" -> Femenino, 28 años, embarazada=true, alérgica a Penicilina
/// - UUID que inicia con "33333333-" -> Masculino, 72 años, hipertensión y diabetes, alérgico a AINEs
/// - Cualquier otro UUID válido      -> Masculino, 35 años, sin alergias conocidas
/// </summary>
public sealed class ExpedienteClinicoClienteSimulado : IExpedienteClinicoCliente
{
    public Task<ExpedientePacienteDto?> BuscarPacientePorUuidAsync(
        Guid pacienteUuid,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (pacienteUuid == Guid.Empty)
        {
            return Task.FromResult<ExpedientePacienteDto?>(null);
        }

        var texto = pacienteUuid.ToString("D");

        if (texto.StartsWith("00000000-", StringComparison.OrdinalIgnoreCase))
        {
            return Task.FromResult<ExpedientePacienteDto?>(null);
        }

        ExpedientePacienteDto paciente = texto switch
        {
            var s when s.StartsWith("22222222-", StringComparison.OrdinalIgnoreCase) =>
                new ExpedientePacienteDto(
                    pacienteUuid,
                    "María Fernanda López (Simulado)",
                    DateOnly.FromDateTime(DateTime.UtcNow.AddYears(-28)),
                    EdadAnios: 28,
                    Sexo: "F",
                    EstaEmbarazada: true,
                    GrupoSanguineo: GrupoSanguineo.O,
                    FactorRh: FactorRh.Negativo,
                    Alergias: ["Penicilina", "Sulfas"],
                    AntecedentesCronicos: ["Anemia gestacional leve"]),

            var s when s.StartsWith("33333333-", StringComparison.OrdinalIgnoreCase) =>
                new ExpedientePacienteDto(
                    pacienteUuid,
                    "Roberto García Hernández (Simulado)",
                    DateOnly.FromDateTime(DateTime.UtcNow.AddYears(-72)),
                    EdadAnios: 72,
                    Sexo: "M",
                    EstaEmbarazada: false,
                    GrupoSanguineo: GrupoSanguineo.A,
                    FactorRh: FactorRh.Positivo,
                    Alergias: ["AINEs", "Ketorolaco"],
                    AntecedentesCronicos: ["Hipertensión arterial", "Diabetes mellitus tipo 2"]),

            _ =>
                new ExpedientePacienteDto(
                    pacienteUuid,
                    "Juan Pérez Ramírez (Simulado)",
                    DateOnly.FromDateTime(DateTime.UtcNow.AddYears(-35)),
                    EdadAnios: 35,
                    Sexo: "M",
                    EstaEmbarazada: false,
                    GrupoSanguineo: GrupoSanguineo.O,
                    FactorRh: FactorRh.Positivo,
                    Alergias: Array.Empty<string>(),
                    AntecedentesCronicos: Array.Empty<string>())
        };

        return Task.FromResult<ExpedientePacienteDto?>(paciente);
    }

    public async Task<IReadOnlyList<string>> ObtenerAlergiasAsync(
        Guid pacienteUuid,
        CancellationToken cancellationToken = default)
    {
        var paciente = await BuscarPacientePorUuidAsync(pacienteUuid, cancellationToken);
        return paciente?.Alergias ?? Array.Empty<string>();
    }

    public Task<Guid> RegistrarPacienteProvisionalAsync(
        SolicitudPacienteProvisional solicitud,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(solicitud);
        cancellationToken.ThrowIfCancellationRequested();

        // [Suposición]: Mientras Expediente confirma su endpoint, generamos un UUID v4 provisional válido.
        return Task.FromResult(Guid.NewGuid());
    }

    public Task<bool> VincularPacienteProvisionalAsync(
        Guid pacienteUuidProvisional,
        Guid pacienteUuidReal,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var valido = pacienteUuidProvisional != Guid.Empty &&
                     pacienteUuidReal != Guid.Empty &&
                     pacienteUuidProvisional != pacienteUuidReal;

        return Task.FromResult(valido);
    }
}
