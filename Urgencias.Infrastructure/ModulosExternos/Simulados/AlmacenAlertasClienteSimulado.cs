using System.Net;
using Urgencias.Application.ModulosExternos;

namespace Urgencias.Infrastructure.ModulosExternos.Simulados;

/// <summary>
/// SIMULADO de las alertas de insumos de Almacén mientras publican su URL.
/// Sin estado (funciona igual con 3 réplicas): siempre devuelve las mismas dos alertas y acepta el acuse.
/// </summary>
public sealed class AlmacenAlertasClienteSimulado : IAlmacenAlertasCliente
{
    private static readonly IReadOnlyList<AlertaInsumoDto> Alertas =
    [
        new("ALR-SIM-0001", "Solución Hartmann 1000 ml", "3 piezas", new DateTime(2026, 12, 10, 21, 15, 0, DateTimeKind.Unspecified)),
        new("ALR-SIM-0002", "Catéter intravenoso 18G", "Agotado", new DateTime(2026, 12, 10, 22, 40, 0, DateTimeKind.Unspecified))
    ];

    public Task<IReadOnlyList<AlertaInsumoDto>> ListarAlertasPendientesAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(Alertas);
    }

    public Task AcusarAlertaAsync(string alertaId, Guid personalUuid, string? tokenUsuario, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (!Alertas.Any(a => a.AlertaId == alertaId))
        {
            throw new HttpRequestException("La alerta no existe (simulado).", null, HttpStatusCode.NotFound);
        }

        return Task.CompletedTask;
    }
}
