using Urgencias.Domain.Entidades;

namespace Urgencias.Application.Repositorios;

/// <summary>
/// Persistencia de validaciones de derechohabiencia (CU02), incluyendo rechazos.
/// </summary>
public interface IValidacionDerechohabienciaRepositorio
{
    Task GuardarAsync(ValidacionDerechohabiencia validacion, CancellationToken cancellationToken = default);

    Task<ValidacionDerechohabiencia?> ObtenerUltimaPorPacienteAsync(
        Guid pacienteUuid,
        CancellationToken cancellationToken = default);
}
