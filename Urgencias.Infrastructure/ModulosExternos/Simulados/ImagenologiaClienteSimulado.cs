using Urgencias.Application.ModulosExternos;
using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Domain.Comun;
using Urgencias.Domain.Enums;

namespace Urgencias.Infrastructure.ModulosExternos.Simulados;

/// <summary>
/// SIMULADO de Imagenología con su contrato real, para trabajar sin su API.
/// No guarda nada en memoria (funciona igual con varias réplicas de la API):
/// - El folio sale de la claveOrigen: la misma clave da el mismo folio, igual que la API real al reintentar.
/// - Al consultar un folio simulado, el estudio ya está INFORMADA con un informe de ejemplo.
/// - El catálogo son los 6 códigos que confirmó Imagenología.
/// </summary>
public sealed class ImagenologiaClienteSimulado : IImagenologiaCliente
{
    private const string PrefijoFolio = "IMG-SIM-";

    private static readonly IReadOnlyList<EstudioCatalogoDto> Catalogo =
    [
        new(CodigosImagenologia.DeEstudio(TipoEstudioImagen.Radiografia), "Radiografía", "RX", false, null),
        new(CodigosImagenologia.DeEstudio(TipoEstudioImagen.RadiografiaPortatil), "Radiografía portátil", "RX", false, null),
        new(CodigosImagenologia.DeEstudio(TipoEstudioImagen.Fluoroscopia), "Fluoroscopía", "RX", false, null),
        new(CodigosImagenologia.DeEstudio(TipoEstudioImagen.Ultrasonido), "Ultrasonido", "US", false, null),
        new(CodigosImagenologia.DeEstudio(TipoEstudioImagen.Tomografia), "Tomografía", "CT", false, null),
        new(CodigosImagenologia.DeEstudio(TipoEstudioImagen.Resonancia), "Resonancia", "MR", false, null)
    ];

    public DepartamentoExterno Departamento => DepartamentoExterno.Imagenologia;

    public Task<AcuseSolicitudEstudio> CrearSolicitudAsync(
        SolicitudEstudioImagen solicitud,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(solicitud);
        cancellationToken.ThrowIfCancellationRequested();

        return Task.FromResult(new AcuseSolicitudEstudio(
            FolioDesde(solicitud.ClaveOrigen),
            CodigosImagenologia.EstadoSolicitada));
    }

    public Task<EstadoEstudioImagenDto?> ConsultarSolicitudAsync(
        string folioSolicitud,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (!EsFolioSimulado(folioSolicitud))
        {
            return Task.FromResult<EstadoEstudioImagenDto?>(null);
        }

        var ahora = FechaHoraLocal.Ahora();

        // Estudio en null: el simulador no sabe qué se pidió (no guarda estado).
        EstadoEstudioImagenDto estado = new(
            folioSolicitud,
            null,
            CodigosImagenologia.EstadoInformada,
            ahora,
            null,
            new RealizacionEstudioDto("ACC-SIM-0001", null, null, ahora),
            new InformeRadiologicoDto(
                "Resultado simulado del estudio.",
                "Estudio simulado sin alteraciones agudas.",
                ahora,
                null,
                true));

        return Task.FromResult<EstadoEstudioImagenDto?>(estado);
    }

    public Task<IReadOnlyList<EstudioCatalogoDto>> ObtenerCatalogoAsync(
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(Catalogo);
    }

    /// <summary>Para CU23: estado genérico de cualquier folio simulado.</summary>
    public async Task<EstadoSolicitudExterna?> ConsultarEstadoAsync(
        string folioExterno,
        CancellationToken cancellationToken = default)
    {
        var estado = await ConsultarSolicitudAsync(folioExterno, cancellationToken);
        return estado?.AEstadoGenerico(DateTimeOffset.UtcNow);
    }

    private static string FolioDesde(Guid claveOrigen) =>
        $"{PrefijoFolio}{claveOrigen.ToString("N")[..12].ToUpperInvariant()}";

    private static bool EsFolioSimulado(string? folio) =>
        !string.IsNullOrWhiteSpace(folio) && folio.StartsWith(PrefijoFolio, StringComparison.Ordinal);
}
