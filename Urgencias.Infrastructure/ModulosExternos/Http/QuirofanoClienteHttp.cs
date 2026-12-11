using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Urgencias.Application.ModulosExternos;
using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Application.Repositorios;
using Urgencias.Domain.Constantes;
using Urgencias.Domain.Entidades;
using Urgencias.Domain.Enums;

namespace Urgencias.Infrastructure.ModulosExternos.Http;

/// <summary>
/// Cliente HTTP real de Quirófano (equipo 8), usado cuando ModulosExternos:UsarSimulados = false.
/// Rutas y JSON según el contrato acordado (INTEGRACION-URGENCIAS):
/// - GET  /api/externa/v1/procedimientos
/// - POST /api/externa/v1/solicitudes-cirugia   (claveOrigen evita duplicados en reintentos)
/// - GET  /api/externa/v1/solicitudes-cirugia/{folioSolicitud}
/// Token: POST /api/auth/token con client_id y client_secret (formulario). Desde Docker usar
/// http://host.docker.internal:5107 o la IP de Quirófano, configurado en el .env.
/// </summary>
public sealed class QuirofanoClienteHttp : ClienteModuloExternoHttpBase, IQuirofanoCliente
{
    public QuirofanoClienteHttp(
        IHttpClientFactory httpClientFactory,
        IGestorTokenModuloExterno gestorToken,
        ISolicitudExternaRepositorio solicitudRepositorio,
        IOptionsMonitor<OpcionesModulosExternos> opciones,
        ILogger<QuirofanoClienteHttp> logger)
        : base(
            DepartamentoExterno.Quirofano,
            httpClientFactory,
            gestorToken,
            solicitudRepositorio,
            opciones,
            logger)
    {
    }

    public async Task<IReadOnlyList<ProcedimientoQuirurgicoDto>> ObtenerProcedimientosAsync(
        CancellationToken cancellationToken = default)
    {
        var sobre = await ConsultarGetAsync<Sobre<List<ProcedimientoQuirurgicoDto>>>(
            "/api/externa/v1/procedimientos",
            cancellationToken);

        return sobre?.Data?.Attributes ?? [];
    }

    public async Task<AcuseSolicitudCirugia> EnviarSolicitudCirugiaAsync(
        SolicitudCirugia solicitud,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(solicitud);

        var registro = new SolicitudExternaRegistro
        {
            ModuloOrigen = RolesUrgencias.CodigoModuloUrgencias,
            Modulo = DepartamentoExterno.Quirofano,
            UidOrigen = solicitud.ClaveOrigen,
            PacienteUuid = solicitud.PacienteUuid,
            FolioIngreso = solicitud.FolioReferencia,
            Estado = EstadoSolicitudExternaRegistro.Pendiente
        };

        var payload = new
        {
            data = new
            {
                type = "solicitudCirugia",
                attributes = new
                {
                    moduloOrigen = RolesUrgencias.CodigoModuloUrgencias,
                    claveOrigen = solicitud.ClaveOrigen.ToString("D"),
                    folioReferencia = solicitud.FolioReferencia,
                    pacienteUuid = solicitud.PacienteUuid.ToString("D"),
                    medicoSolicitanteUuid = solicitud.MedicoSolicitanteUuid.ToString("D"),
                    claveProcedimiento = solicitud.ClaveProcedimiento,
                    diagnostico = solicitud.Diagnostico,
                    cie10 = solicitud.Cie10,
                    tipoCirugia = solicitud.TipoCirugia == TipoCirugia.Emergencia ? "EMERGENCIA" : "URGENTE",
                    edadPaciente = solicitud.EdadPaciente,
                    pacienteEmbarazada = solicitud.PacienteEmbarazada,
                    requiereSangre = solicitud.RequiereSangre,
                    componenteSangre = solicitud.RequiereSangre ? solicitud.ComponenteSangre : null,
                    unidadesSangre = solicitud.RequiereSangre ? solicitud.UnidadesSangre : null,
                    // Campo opcional propuesto a Quirófano (traspaso de sangre de estabilización).
                    sangreEstabilizacion = solicitud.SangreEstabilizacion
                }
            }
        };

        var (_, sobre) = await EnviarConRegistroPrevioAsync<object, Sobre<AtributosAcuse>>(
            registro,
            "/api/externa/v1/solicitudes-cirugia",
            payload,
            r => (r.Data?.Attributes?.FolioSolicitud,
                  MapearEstado(r.Data?.Attributes?.Estado),
                  r.Data?.Attributes?.Estado),
            cancellationToken);

        var atributos = sobre?.Data?.Attributes
            ?? throw new HttpRequestException("Quirófano respondió sin datos de la solicitud.");

        return new AcuseSolicitudCirugia(
            atributos.FolioSolicitud ?? string.Empty,
            atributos.Estado ?? "SOLICITADA",
            atributos.FechaSolicitud,
            LeerAvisos(atributos.Avisos));
    }

    public async Task<EstadoSolicitudCirugiaDto?> ConsultarSolicitudAsync(
        string folioSolicitud,
        CancellationToken cancellationToken = default)
    {
        var sobre = await ConsultarGetAsync<Sobre<AtributosEstado>>(
            $"/api/externa/v1/solicitudes-cirugia/{Uri.EscapeDataString(folioSolicitud)}",
            cancellationToken);

        var a = sobre?.Data?.Attributes;
        if (a is null)
        {
            return null;
        }

        var cirugia = a.Cirugia is null
            ? null
            : new CirugiaProgramadaDto(
                a.Cirugia.FolioCirugia ?? string.Empty,
                a.Cirugia.Estado ?? string.Empty,
                a.Cirugia.ClaveSala,
                a.Cirugia.InicioProgramado,
                a.Cirugia.FinProgramado);

        return new EstadoSolicitudCirugiaDto(
            a.FolioSolicitud ?? folioSolicitud,
            a.FolioReferencia,
            a.Estado ?? string.Empty,
            a.MotivoRechazo,
            cirugia);
    }

    private static EstadoSolicitudExternaRegistro MapearEstado(string? estado) => estado?.ToUpperInvariant() switch
    {
        "RECHAZADA" => EstadoSolicitudExternaRegistro.Rechazada,
        "CANCELADA" => EstadoSolicitudExternaRegistro.Cancelada,
        _ => EstadoSolicitudExternaRegistro.Enviada
    };

    private static IReadOnlyList<string> LeerAvisos(JsonElement? avisos)
    {
        if (avisos is not { ValueKind: JsonValueKind.Array } arreglo)
        {
            return [];
        }

        return arreglo.EnumerateArray()
            .Select(FormatearAviso)
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .ToList();
    }

    private static string FormatearAviso(JsonElement elemento)
    {
        if (elemento.ValueKind == JsonValueKind.String)
        {
            return elemento.GetString() ?? string.Empty;
        }

        if (elemento.ValueKind == JsonValueKind.Object)
        {
            var detalle = LeerTextoObjeto(elemento, "detalle") ?? LeerTextoObjeto(elemento, "mensaje");
            var folio = LeerTextoObjeto(elemento, "folioSolicitud");
            var estado = LeerTextoObjeto(elemento, "estado");

            if (!string.IsNullOrWhiteSpace(detalle))
            {
                return string.IsNullOrWhiteSpace(folio) ? detalle : $"{folio}: {detalle}";
            }

            if (!string.IsNullOrWhiteSpace(folio))
            {
                return string.IsNullOrWhiteSpace(estado) ? folio : $"{folio} ({estado})";
            }
        }

        return elemento.GetRawText();
    }

    private static string? LeerTextoObjeto(JsonElement objeto, string nombre)
    {
        foreach (var prop in objeto.EnumerateObject())
        {
            if (string.Equals(prop.Name, nombre, StringComparison.OrdinalIgnoreCase) &&
                prop.Value.ValueKind == JsonValueKind.String)
            {
                return prop.Value.GetString();
            }
        }

        return null;
    }

    // Sobre del contrato: { "data": { "type": "...", "attributes": ... } }
    private sealed record Sobre<T>(DatosSobre<T>? Data);

    private sealed record DatosSobre<T>(string? Type, T? Attributes);

    private sealed record AtributosAcuse(
        string? FolioSolicitud,
        string? Estado,
        DateTime? FechaSolicitud,
        JsonElement? Avisos);

    private sealed record AtributosEstado(
        string? FolioSolicitud,
        string? FolioReferencia,
        string? Estado,
        string? MotivoRechazo,
        AtributosCirugia? Cirugia);

    private sealed record AtributosCirugia(
        string? FolioCirugia,
        string? Estado,
        string? ClaveSala,
        DateTime? InicioProgramado,
        DateTime? FinProgramado);
}
