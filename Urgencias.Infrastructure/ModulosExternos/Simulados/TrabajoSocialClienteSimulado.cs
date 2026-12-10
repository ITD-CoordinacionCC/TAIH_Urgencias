using Urgencias.Application.ModulosExternos;
using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Domain.Enums;

namespace Urgencias.Infrastructure.ModulosExternos.Simulados;

/// <summary>
/// SIMULADO SIN ESTADO del módulo de Trabajo Social (equipo 4).
/// Se reemplaza por un cliente HTTP real cuando Trabajo Social publique su API,
/// sin tocar ningún handler ni controlador de Urgencias.
///
/// Reglas deterministas para facilitar pruebas manuales y automatizadas:
/// - UUID que inicia con "00000000-" -> NoRegistrado
/// - UUID que inicia con "11111111-" -> Vencido
/// - Cualquier otro UUID válido      -> Vigente (Trabajador)
/// </summary>
public sealed class TrabajoSocialClienteSimulado : ITrabajoSocialCliente
{
    private static readonly IReadOnlyList<ConsultorioDisponibleDto> ConsultoriosSimulados =
    [
        new("CONS-REANIM", "Sala de Reanimación", "Choque", "MED-001", "Dra. Sofía Herrera", true, 2),
        new("CONS-01", "Consultorio 1", "Urgencias Adultos", "MED-002", "Dr. Carlos Mendoza", true, 3),
        new("CONS-02", "Consultorio 2", "Urgencias Adultos", "MED-003", "Dra. Laura Morales", true, 3),
        new("CONS-03", "Consultorio 3", "Urgencias Pediatría", "MED-004", "Dr. Javier Ríos", true, 2),
        new("CONS-04", "Consultorio 4", "Observación", "MED-005", "Dra. Patricia Luna", false, 2)
    ];

    public Task<IReadOnlyList<ConsultorioDisponibleDto>> ObtenerConsultoriosDisponiblesAsync(
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        IReadOnlyList<ConsultorioDisponibleDto> disponibles = ConsultoriosSimulados
            .Where(c => c.Disponible)
            .ToList();

        return Task.FromResult(disponibles);
    }

    public Task<ResultadoDerechohabienciaExterno> ValidarDerechohabienciaAsync(
        Guid pacienteUuid,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var texto = pacienteUuid.ToString("D");

        ResultadoDerechohabienciaExterno resultado = texto switch
        {
            var s when s.StartsWith("00000000-", StringComparison.OrdinalIgnoreCase) =>
                new ResultadoDerechohabienciaExterno(
                    pacienteUuid,
                    EstadoDerechohabiencia.NoRegistrado,
                    null,
                    "El UUID del paciente no figura en el padrón de derechohabientes ISSSTE (simulado)."),

            var s when s.StartsWith("11111111-", StringComparison.OrdinalIgnoreCase) =>
                new ResultadoDerechohabienciaExterno(
                    pacienteUuid,
                    EstadoDerechohabiencia.Vencido,
                    "Trabajador",
                    "La vigencia de derechohabiencia ISSSTE se encuentra vencida (simulado)."),

            _ =>
                new ResultadoDerechohabienciaExterno(
                    pacienteUuid,
                    EstadoDerechohabiencia.Vigente,
                    "Trabajador",
                    null)
        };

        return Task.FromResult(resultado);
    }

    public Task<AcuseNotificacionTrabajoSocial> EnviarNotificacionAsync(
        SolicitudNotificacionTrabajoSocial solicitud,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(solicitud);
        cancellationToken.ThrowIfCancellationRequested();

        var folio = $"TS-SIM-{Guid.NewGuid().ToString("N")[..12].ToUpperInvariant()}";
        return Task.FromResult(new AcuseNotificacionTrabajoSocial(folio, DateTimeOffset.UtcNow));
    }
}
