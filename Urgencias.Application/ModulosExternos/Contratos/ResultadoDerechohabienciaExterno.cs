using Urgencias.Domain.Enums;

namespace Urgencias.Application.ModulosExternos.Contratos;

/// <summary>
/// Respuesta de Trabajo Social al validar derechohabiencia por UUID (CU02).
/// [Suposición]: Estructura propuesta mientras Trabajo Social (equipo 4) publica su API.
/// </summary>
public sealed record ResultadoDerechohabienciaExterno(
    Guid PacienteUuid,
    EstadoDerechohabiencia Estado,
    string? TipoDerechohabiente,
    string? MotivoDetalle);
