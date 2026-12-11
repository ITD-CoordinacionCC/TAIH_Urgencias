using System.Net;
using Urgencias.Application.ModulosExternos;
using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Domain.Comun;
using Urgencias.Domain.Enums;

namespace Urgencias.Infrastructure.ModulosExternos.Simulados;

/// <summary>
/// SIMULADO de Almacén con su contrato, mientras no tengamos su URL ni el token de Seguridad.
/// No guarda nada en memoria (funciona igual con varias réplicas de la API). Reglas solo para probar:
/// - El catálogo son las claves de ejemplo que les mandamos (no son las oficiales).
/// - Una clave fuera del catálogo: 422 (rechazo de datos).
/// - El folio sale del borradorId: el mismo borradorId da el mismo folio, igual que Almacén al reintentar.
/// - Al consultar el seguimiento, la requisición ya está SURTIDA con un folio de salida (SAL-SIM-...).
/// </summary>
public sealed class AlmacenClienteSimulado : IAlmacenCliente
{
    private const string PrefijoFolio = "ALM-SIM-";
    private const string PrefijoSalida = "SAL-SIM-";

    private static readonly IReadOnlyList<InsumoCatalogoDto> Catalogo =
    [
        new("INS-GASA-10", "Gasa estéril 10 x 10 cm", "paquete"),
        new("INS-CAT-18G", "Catéter venoso periférico 18G", "pieza"),
        new("INS-CAT-14G", "Catéter venoso periférico 14G", "pieza"),
        new("INS-VENO-01", "Equipo de venoclisis (normogotero)", "pieza"),
        new("INS-JER-10ML", "Jeringa desechable 10 ml", "pieza"),
        new("INS-SUT-30", "Sutura de nylon 3-0", "sobre"),
        new("INS-VENDA-10", "Venda elástica 10 cm", "pieza"),
        new("INS-GUAN-EST", "Guantes estériles", "par"),
        new("INS-FOLEY-16", "Sonda Foley 16 Fr con bolsa recolectora", "pieza"),
        new("INS-TET-75", "Tubo endotraqueal 7.5", "pieza"),
        new("INS-OXI-MASC", "Mascarilla con reservorio de oxígeno", "pieza"),
        new("INS-COMP-EST", "Compresas estériles", "paquete"),
        new("INS-ELEC-ECG", "Electrodos para monitoreo cardiaco", "paquete")
    ];

    public DepartamentoExterno Departamento => DepartamentoExterno.Almacen;

    public Task<AcuseSolicitudInsumos> CrearSolicitudAsync(
        SolicitudInsumosAlmacen solicitud,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(solicitud);
        cancellationToken.ThrowIfCancellationRequested();

        var desconocida = solicitud.Partidas.FirstOrDefault(p => !ExisteEnCatalogo(p.Clave));
        if (desconocida is not null)
        {
            throw new HttpRequestException(
                $"La clave {desconocida.Clave} no existe en el catálogo de Almacén (simulado).",
                null,
                HttpStatusCode.UnprocessableEntity);
        }

        return Task.FromResult(new AcuseSolicitudInsumos(
            $"{PrefijoFolio}{Sufijo(solicitud.BorradorId)}",
            CodigosAlmacen.EstadoSolicitada));
    }

    public Task<SeguimientoInsumosDto?> ConsultarSeguimientoAsync(
        string folio,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (!EsFolioSimulado(folio))
        {
            return Task.FromResult<SeguimientoInsumosDto?>(null);
        }

        // Partidas en null: el simulador no sabe qué se pidió (no guarda estado).
        SeguimientoInsumosDto seguimiento = new(
            folio,
            CodigosAlmacen.EstadoSurtida,
            null,
            [FolioSalidaDe(folio)],
            FechaHoraLocal.Ahora());

        return Task.FromResult<SeguimientoInsumosDto?>(seguimiento);
    }

    public Task<string> ConfirmarRecepcionAsync(
        string folio,
        AcuseRecepcionInsumos acuse,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(acuse);
        cancellationToken.ThrowIfCancellationRequested();

        if (!EsFolioSimulado(folio) ||
            !string.Equals(acuse.FolioSalida, FolioSalidaDe(folio), StringComparison.OrdinalIgnoreCase))
        {
            throw new HttpRequestException("Folio de salida no encontrado (simulado).", null, HttpStatusCode.NotFound);
        }

        return Task.FromResult(CodigosAlmacen.EstadoRecibida);
    }

    public Task<IReadOnlyList<InsumoCatalogoDto>> ObtenerCatalogoAsync(
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(Catalogo);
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

        EstadoSolicitudExterna estado = new(
            folioExterno,
            CodigosAlmacen.AEstadoGenerico(CodigosAlmacen.EstadoSurtida),
            null,
            DateTimeOffset.UtcNow);

        return Task.FromResult<EstadoSolicitudExterna?>(estado);
    }

    private static bool ExisteEnCatalogo(string? clave) =>
        Catalogo.Any(i => string.Equals(i.Clave, clave, StringComparison.OrdinalIgnoreCase));

    private static string Sufijo(Guid uid) => uid.ToString("N")[..12].ToUpperInvariant();

    private static string FolioSalidaDe(string folio) => $"{PrefijoSalida}{folio[PrefijoFolio.Length..]}";

    private static bool EsFolioSimulado(string? folio) =>
        !string.IsNullOrWhiteSpace(folio) && folio.StartsWith(PrefijoFolio, StringComparison.Ordinal);
}
