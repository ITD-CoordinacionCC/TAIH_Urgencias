using System.Net;
using Urgencias.Application.ModulosExternos;
using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Domain.Comun;
using Urgencias.Domain.Enums;

namespace Urgencias.Infrastructure.ModulosExternos.Simulados;

/// <summary>
/// SIMULADO de Banco de Sangre v0.3.0 mientras Seguridad define los tokens.
/// No guarda nada en memoria (funciona igual con varias réplicas de la API). Reglas inventadas solo para probar:
/// - Más de 4 unidades en una sola petición: 422 (rechazo de datos).
/// - Al consultar un folio simulado, Banco ya lo entregó completo.
/// - Crioprecipitado: sin disponibilidad (como el 503 real).
/// El folio simulado es determinista: el mismo UID da el mismo folio, igual que el Banco real al reintentar.
/// </summary>
public sealed class BancoDeSangreClienteSimulado : IBancoDeSangreCliente
{
    private const string PrefijoFolio = "BS-SIM-";
    private const int UnidadesMaximasSimuladas = 4;

    public DepartamentoExterno Departamento => DepartamentoExterno.BancoDeSangre;

    public Task<AcuseSolicitudSangre> CrearSolicitudAsync(
        SolicitudSangre solicitud,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(solicitud);
        cancellationToken.ThrowIfCancellationRequested();

        ValidarCantidad(solicitud.Cantidad);

        return Task.FromResult(new AcuseSolicitudSangre(
            FolioDesde(solicitud.UidSolicitudOrigen),
            CodigosBancoSangre.EstadoRecibida));
    }

    public Task<AcuseSolicitudSangre> SolicitarAdicionalesAsync(
        string folioBancoSangre,
        AdicionalSangre adicional,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(adicional);
        cancellationToken.ThrowIfCancellationRequested();

        if (!EsFolioSimulado(folioBancoSangre))
        {
            throw new HttpRequestException("Folio no encontrado (simulado).", null, HttpStatusCode.NotFound);
        }

        ValidarCantidad(adicional.Cantidad);

        return Task.FromResult(new AcuseSolicitudSangre(folioBancoSangre, CodigosBancoSangre.EstadoEnAtencion));
    }

    public Task<EstadoSolicitudSangreDto?> ConsultarSolicitudAsync(
        string folioBancoSangre,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (!EsFolioSimulado(folioBancoSangre))
        {
            return Task.FromResult<EstadoSolicitudSangreDto?>(null);
        }

        // Entregadas en null: el simulador no sabe cuántas se pidieron (no guarda estado).
        EstadoSolicitudSangreDto estado = new(
            folioBancoSangre,
            CodigosBancoSangre.EstadoEntregada,
            Entregadas: null,
            Motivo: null,
            FechaHoraLocal.Ahora());

        return Task.FromResult<EstadoSolicitudSangreDto?>(estado);
    }

    public Task<bool> ConsultarDisponibilidadAsync(
        ComponenteSanguineo componente,
        GrupoSanguineo? grupo,
        FactorRh? factorRh,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(componente != ComponenteSanguineo.Crioprecipitado);
    }

    /// <summary>Para CU23: estado genérico de cualquier folio simulado.</summary>
    public Task<EstadoSolicitudExterna?> ConsultarEstadoAsync(
        string folioExterno,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (!EsFolioSimulado(folioExterno))
        {
            return Task.FromResult<EstadoSolicitudExterna?>(null);
        }

        EstadoSolicitudExterna estado = new(folioExterno, EstadoSolicitud.Atendida, null, DateTimeOffset.UtcNow);
        return Task.FromResult<EstadoSolicitudExterna?>(estado);
    }

    private static void ValidarCantidad(int cantidad)
    {
        if (cantidad > UnidadesMaximasSimuladas)
        {
            throw new HttpRequestException(
                $"Sin disponibilidad suficiente: solo hay {UnidadesMaximasSimuladas} unidades (simulado).",
                null,
                HttpStatusCode.UnprocessableEntity);
        }
    }

    private static string FolioDesde(Guid uidSolicitudOrigen) =>
        $"{PrefijoFolio}{uidSolicitudOrigen.ToString("N")[..12].ToUpperInvariant()}";

    private static bool EsFolioSimulado(string? folio) =>
        !string.IsNullOrWhiteSpace(folio) && folio.StartsWith(PrefijoFolio, StringComparison.Ordinal);
}
