using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Urgencias.Application.ModulosExternos;
using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Application.Repositorios;
using Urgencias.Domain.Comun;
using Urgencias.Domain.Constantes;
using Urgencias.Domain.Entidades;
using Urgencias.Domain.Enums;

namespace Urgencias.Infrastructure.ModulosExternos.Http;

/// <summary>
/// Cliente HTTP real de Servicio de Farmacias (equipo 5), alineado a TAIH_Farmacias:
/// - GET  /api/medicamentos?claveMedicamento=... (FAR-1, sobre data.attributes[])
/// - POST /api/recetas                           (FAR-3, sobre data.attributes, idempotente por moduloOrigen+folioReferencia)
/// - GET  /api/recetas/{folioReceta}             (FAR-4, sobre data.attributes)
/// Token: POST /api/auth/token (HS256) o JWT RS256 de Seguridad. Puerto oficial: 5109.
/// </summary>
public sealed partial class FarmaciaClienteHttp : ClienteModuloExternoHttpBase, IFarmaciaCliente
{
    public FarmaciaClienteHttp(
        IHttpClientFactory httpClientFactory,
        IGestorTokenModuloExterno gestorToken,
        ISolicitudExternaRepositorio solicitudRepositorio,
        IOptionsMonitor<OpcionesModulosExternos> opciones,
        ILogger<FarmaciaClienteHttp> logger)
        : base(
            DepartamentoExterno.Farmacia,
            httpClientFactory,
            gestorToken,
            solicitudRepositorio,
            opciones,
            logger)
    {
    }

    public DepartamentoExterno Departamento => Modulo;

    public async Task<MedicamentoCuadroBasico?> BuscarEnCuadroBasicoAsync(
        string clave,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(clave))
        {
            return null;
        }

        var sobre = await ConsultarGetAsync<Sobre<List<AtributoMedicamento>>>(
            $"/api/medicamentos?claveMedicamento={Uri.EscapeDataString(clave.Trim())}",
            cancellationToken);

        var encontrado = sobre?.Data?.Attributes?
            .FirstOrDefault(m => m.Activo != false && !string.IsNullOrWhiteSpace(m.ClaveMedicamento));

        if (encontrado is null)
        {
            return null;
        }

        var descripcion = string.Join(" ", new[]
        {
            encontrado.NombreGenerico ?? encontrado.DenominacionGenerica,
            encontrado.Concentracion,
            encontrado.Presentacion
        }.Where(s => !string.IsNullOrWhiteSpace(s)));

        return new MedicamentoCuadroBasico(
            encontrado.ClaveMedicamento!,
            string.IsNullOrWhiteSpace(descripcion) ? encontrado.ClaveMedicamento! : descripcion);
    }

    public async Task<AcuseRecetaFarmacia> EnviarRecetaAsync(
        SolicitudMedicamento solicitud,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(solicitud);

        // Idempotencia: Farmacia deduplica por (moduloOrigen, folioReferencia); derivarlo de ClaveOrigen garantiza mismo folio al reintentar.
        var folioReferencia = $"URG-REC-{solicitud.ClaveOrigen:N}"[..24].ToUpperInvariant();

        var registro = new SolicitudExternaRegistro
        {
            ModuloOrigen = RolesUrgencias.CodigoModuloUrgencias,
            Modulo = DepartamentoExterno.Farmacia,
            UidOrigen = solicitud.ClaveOrigen,
            PacienteUuid = solicitud.PacienteUuid,
            FolioIngreso = solicitud.FolioIngreso,
            Estado = EstadoSolicitudExternaRegistro.Pendiente
        };

        var payload = new
        {
            data = new
            {
                type = "receta",
                attributes = new
                {
                    moduloOrigen = RolesUrgencias.CodigoModuloUrgencias,
                    folioReferencia,
                    pacienteUuid = solicitud.PacienteUuid.ToString("D"),
                    medicoPersonalUuid = solicitud.MedicoUuid?.ToString("D"),
                    cedulaMedico = (string?)null,
                    tipoReceta = "ORDINARIA",
                    alergiasValidadasExpediente = true,
                    fechaEmision = HoraMexico.Formatear(DateTime.UtcNow),
                    partidas = solicitud.Partidas.Select(p => new
                    {
                        claveMedicamento = p.ClaveCuadroBasico,
                        dosis = p.Dosis,
                        viaAdministracion = MapearVia(p.Via),
                        frecuenciaHoras = ExtraerFrecuenciaHoras(p.Frecuencia),
                        duracionDias = 1,
                        cantidadSolicitada = p.Cantidad
                    }).ToArray()
                }
            }
        };

        var (_, sobre) = await EnviarConRegistroPrevioAsync<object, Sobre<AtributosRecetaCreada>>(
            registro,
            "/api/recetas",
            payload,
            r => (r.Data?.Attributes?.FolioReceta,
                  MapearEstadoRegistro(r.Data?.Attributes?.Estado),
                  r.Data?.Attributes?.Estado),
            cancellationToken);

        var a = sobre?.Data?.Attributes
            ?? throw new HttpRequestException("Farmacia respondió sin datos de la receta.");

        var estado = a.Estado ?? CodigosFarmacia.EstadoListaParaRecoger;
        var partidasSurtidas = solicitud.Partidas.Select(p =>
            new PartidaSurtidaFarmacia(
                p.ClaveCuadroBasico,
                p.Cantidad,
                string.Equals(estado, CodigosFarmacia.EstadoRechazada, StringComparison.OrdinalIgnoreCase) ? 0 : p.Cantidad))
            .ToList();

        var mensaje = a.MotivoRechazo
            ?? (a.ObservacionesClinicas is { Count: > 0 } ? string.Join("; ", a.ObservacionesClinicas) : null);

        return new AcuseRecetaFarmacia(
            a.FolioReceta ?? string.Empty,
            estado,
            partidasSurtidas,
            mensaje);
    }

    public async Task<AcuseRecetaFarmacia?> ConsultarRecetaAsync(
        string folioFarmacia,
        CancellationToken cancellationToken = default)
    {
        var sobre = await ConsultarGetAsync<Sobre<AtributosEstadoReceta>>(
            $"/api/recetas/{Uri.EscapeDataString(folioFarmacia)}",
            cancellationToken);

        var a = sobre?.Data?.Attributes;
        if (a is null)
        {
            return null;
        }

        return new AcuseRecetaFarmacia(
            a.FolioReceta ?? folioFarmacia,
            a.Estado ?? CodigosFarmacia.EstadoListaParaRecoger,
            [],
            a.MotivoRechazo);
    }

    public async Task<EstadoSolicitudExterna?> ConsultarEstadoAsync(
        string folioExterno,
        CancellationToken cancellationToken = default)
    {
        var sobre = await ConsultarGetAsync<Sobre<AtributosEstadoReceta>>(
            $"/api/recetas/{Uri.EscapeDataString(folioExterno)}",
            cancellationToken);

        var a = sobre?.Data?.Attributes;
        if (a is null)
        {
            return null;
        }

        return new EstadoSolicitudExterna(
            a.FolioReceta ?? folioExterno,
            MapearEstadoGenerico(a.Estado),
            a.MotivoRechazo,
            a.FechaActualizacion ?? DateTimeOffset.UtcNow);
    }

    public static int? ExtraerFrecuenciaHoras(string? frecuencia)
    {
        if (string.IsNullOrWhiteSpace(frecuencia))
        {
            return null;
        }

        var match = RegexEntero().Match(frecuencia);
        return match.Success && int.TryParse(match.Value, CultureInfo.InvariantCulture, out var horas) && horas > 0
            ? horas
            : null;
    }

    private static string MapearVia(ViaAdministracion via) => via switch
    {
        ViaAdministracion.Oral => "ORAL",
        ViaAdministracion.Intravenosa => "INTRAVENOSA",
        ViaAdministracion.Intramuscular => "INTRAMUSCULAR",
        ViaAdministracion.Subcutanea => "SUBCUTANEA",
        ViaAdministracion.Inhalada => "INHALATORIA",
        ViaAdministracion.Topica => "TOPICA",
        ViaAdministracion.Sublingual => "SUBLINGUAL",
        ViaAdministracion.Rectal => "RECTAL",
        _ => via.ToString().ToUpperInvariant()
    };

    private static EstadoSolicitud MapearEstadoGenerico(string? estado) => estado?.ToUpperInvariant() switch
    {
        "ENTREGADA" => EstadoSolicitud.Atendida,
        "RECHAZADA" or "CANCELADA" or "VENCIDA" => EstadoSolicitud.Rechazada,
        "RECIBIDA" or "EN_VALIDACION" or CodigosFarmacia.EstadoListaParaRecoger or CodigosFarmacia.EstadoParcialConVale => EstadoSolicitud.Pendiente,
        _ => EstadoSolicitud.Aceptada
    };

    private static EstadoSolicitudExternaRegistro MapearEstadoRegistro(string? estado) => estado?.ToUpperInvariant() switch
    {
        "RECHAZADA" => EstadoSolicitudExternaRegistro.Rechazada,
        "CANCELADA" => EstadoSolicitudExternaRegistro.Cancelada,
        "ENTREGADA" => EstadoSolicitudExternaRegistro.Atendida,
        _ => EstadoSolicitudExternaRegistro.Enviada
    };

    [GeneratedRegex(@"\d+")]
    private static partial Regex RegexEntero();

    private sealed record Sobre<T>(DatosSobre<T>? Data);

    private sealed record DatosSobre<T>(string? Type, T? Attributes);

    private sealed record AtributoMedicamento(
        string? ClaveMedicamento,
        string? NombreGenerico,
        string? DenominacionGenerica,
        string? Concentracion,
        string? Presentacion,
        bool? Activo);

    private sealed record AtributosRecetaCreada(
        string? FolioReceta,
        string? Estado,
        string? MotivoRechazo,
        List<string>? ObservacionesClinicas);

    private sealed record AtributosEstadoReceta(
        string? FolioReceta,
        string? Estado,
        string? MotivoRechazo,
        DateTimeOffset? FechaActualizacion);
}
