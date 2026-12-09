using Urgencias.Application.ModulosExternos;
using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Domain.Enums;

namespace Urgencias.Infrastructure.ModulosExternos.Simulados;

/// <summary>
/// SIMULADO. Comportamiento común de los 4 módulos mientras no existan sus APIs.
/// No guarda nada en memoria, así funciona igual con varias réplicas de la API:
/// - Enviar: acepta la solicitud y genera un folio externo, salvo que la regla del módulo la rechace.
/// - Consultar: cualquier folio que haya generado este simulador se reporta como Atendida.
/// </summary>
public abstract class ModuloExternoSimuladoBase<TSolicitud> : IModuloExterno<TSolicitud>
{
    private readonly string _prefijoFolio;

    protected ModuloExternoSimuladoBase(DepartamentoExterno departamento, string prefijo)
    {
        Departamento = departamento;
        _prefijoFolio = $"{prefijo}-SIM-";
    }

    public DepartamentoExterno Departamento { get; }

    public Task<AcuseSolicitudExterna> EnviarSolicitudAsync(TSolicitud solicitud, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(solicitud);
        cancellationToken.ThrowIfCancellationRequested();

        string? motivoRechazo = EvaluarSolicitud(solicitud);

        AcuseSolicitudExterna acuse = motivoRechazo is null
            ? new AcuseSolicitudExterna(GenerarFolioExterno(), EstadoSolicitud.Aceptada, null)
            : new AcuseSolicitudExterna(null, EstadoSolicitud.Rechazada, motivoRechazo);

        return Task.FromResult(acuse);
    }

    public Task<EstadoSolicitudExterna?> ConsultarEstadoAsync(string folioExterno, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (string.IsNullOrWhiteSpace(folioExterno) || !folioExterno.StartsWith(_prefijoFolio, StringComparison.Ordinal))
        {
            return Task.FromResult<EstadoSolicitudExterna?>(null);
        }

        EstadoSolicitudExterna estado = new(folioExterno, EstadoSolicitud.Atendida, GenerarResultado(), DateTimeOffset.UtcNow);

        return Task.FromResult<EstadoSolicitudExterna?>(estado);
    }

    /// <summary>Regla de rechazo propia de cada módulo simulado. Null significa que se acepta.</summary>
    protected virtual string? EvaluarSolicitud(TSolicitud solicitud) => null;

    /// <summary>Resultado que entrega el módulo al atender la solicitud. Null si no entrega nada.</summary>
    protected virtual string? GenerarResultado() => null;

    private string GenerarFolioExterno() =>
        $"{_prefijoFolio}{Guid.NewGuid().ToString("N")[..12].ToUpperInvariant()}";
}
