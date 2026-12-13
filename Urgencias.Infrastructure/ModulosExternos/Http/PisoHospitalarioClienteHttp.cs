using System.Globalization;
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
/// Cliente HTTP de Piso Hospitalario (equipo 3), con las rutas que Piso confirmó el 10 dic 2026:
/// - GET  /api/camas?estado=LIBRE              (habitación, cama, estado)
/// - POST /api/reservas-cama                   (claveOrigen evita duplicados: un reintento responde 200 con el mismo folio)
/// - GET  /api/reservas-cama/{folioReserva}    SOLICITADA → ASIGNADA (habitación y cama) → PACIENTE_INGRESADO, o RECHAZADA
/// Terapia intensiva es parte de Piso: mismo POST con servicio TERAPIA_INTENSIVA.
/// El diagnóstico va como un solo texto (código CIE-10 y descripción del principal).
/// Token: hoy Piso entra sin token (TokenUrl vacío en el .env); después usará el de Seguridad con rol SERVICIO.
/// </summary>
public sealed class PisoHospitalarioClienteHttp : ClienteModuloExternoHttpBase, IPisoHospitalarioCliente
{
    private const string FormatoFechaLocal = "yyyy-MM-dd'T'HH:mm:ss";

    private readonly TimeProvider _reloj;

    public PisoHospitalarioClienteHttp(
        IHttpClientFactory httpClientFactory,
        IGestorTokenModuloExterno gestorToken,
        ISolicitudExternaRepositorio solicitudRepositorio,
        IOptionsMonitor<OpcionesModulosExternos> opciones,
        ILogger<PisoHospitalarioClienteHttp> logger,
        TimeProvider? reloj = null)
        : base(
            DepartamentoExterno.PisoHospitalario,
            httpClientFactory,
            gestorToken,
            solicitudRepositorio,
            opciones,
            logger)
    {
        _reloj = reloj ?? TimeProvider.System;
    }

    public async Task<DisponibilidadPisoDto> ObtenerDisponibilidadAsync(
        CancellationToken cancellationToken = default)
    {
        var json = await ConsultarGetAsync<JsonElement>("/api/camas?estado=LIBRE", cancellationToken);
        return ContarCamasLibres(json);
    }

    public async Task<AcuseSolicitudIngresoPiso> EnviarSolicitudIngresoAsync(
        SolicitudIngresoPiso solicitud,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(solicitud);

        var registro = new SolicitudExternaRegistro
        {
            ModuloOrigen = RolesUrgencias.CodigoModuloUrgencias,
            Modulo = DepartamentoExterno.PisoHospitalario,
            UidOrigen = solicitud.ClaveOrigen,
            PacienteUuid = solicitud.PacienteUuid,
            FolioIngreso = solicitud.FolioReferencia,
            Estado = EstadoSolicitudExternaRegistro.Pendiente
        };

        var payload = new
        {
            data = new
            {
                type = "reservaCama",
                attributes = new
                {
                    moduloOrigen = RolesUrgencias.CodigoModuloUrgencias,
                    claveOrigen = solicitud.ClaveOrigen.ToString("D"),
                    folioReferencia = solicitud.FolioReferencia,
                    pacienteUuid = solicitud.PacienteUuid.ToString("D"),
                    servicio = EscribirServicio(solicitud.ServicioDestino),
                    // Urgencias lo manda en cuanto el médico decide el ingreso: "ahora", en hora local sin zona.
                    fechaIngresoEstimada = _reloj.GetLocalNow().ToString(FormatoFechaLocal, CultureInfo.InvariantCulture),
                    medicoSolicitanteUuid = solicitud.MedicoSolicitanteUuid.ToString("D"),
                    diagnosticoIngreso = DiagnosticoIngreso(solicitud.Diagnosticos),
                    motivo = solicitud.Motivo,
                    prioridad = solicitud.EsUrgente ? "URGENTE" : "NORMAL",
                    // Piso dijo que puede recibirlos aunque no los guarda.
                    edadPaciente = solicitud.EdadPaciente,
                    pacienteEmbarazada = solicitud.PacienteEmbarazada,
                    sangreEstabilizacion = solicitud.SangreEstabilizacion
                }
            }
        };

        var (_, sobre) = await EnviarConRegistroPrevioAsync<object, Sobre<AtributosReserva>>(
            registro,
            "/api/reservas-cama",
            payload,
            r => (r.Data?.Attributes?.FolioReserva,
                  MapearEstado(r.Data?.Attributes?.Estado),
                  r.Data?.Attributes?.Estado),
            cancellationToken);

        var a = sobre?.Data?.Attributes
            ?? throw new HttpRequestException("Piso Hospitalario respondió sin datos de la reserva.");

        return new AcuseSolicitudIngresoPiso(a.FolioReserva ?? string.Empty, a.Estado ?? "SOLICITADA", null);
    }

    public async Task<EstadoSolicitudIngresoPisoDto?> ConsultarSolicitudAsync(
        string folioSolicitud,
        CancellationToken cancellationToken = default)
    {
        var sobre = await ConsultarGetAsync<Sobre<AtributosReserva>>(
            $"/api/reservas-cama/{Uri.EscapeDataString(folioSolicitud)}",
            cancellationToken);

        var a = sobre?.Data?.Attributes;
        if (a is null)
        {
            return null;
        }

        return new EstadoSolicitudIngresoPisoDto(
            a.FolioReserva ?? folioSolicitud,
            a.FolioReferencia,
            a.Estado ?? string.Empty,
            a.MotivoRechazo,
            DescribirCama(a));
    }

    /// <summary>Texto único que pide Piso: "J18.9 Neumonía, no especificada" (el diagnóstico principal).</summary>
    public static string? DiagnosticoIngreso(IReadOnlyList<DiagnosticoContrato> diagnosticos)
    {
        var principal = diagnosticos.FirstOrDefault(d => d.Tipo == "PRINCIPAL") ?? diagnosticos.FirstOrDefault();
        if (principal is null)
        {
            return null;
        }

        var texto = $"{principal.CodigoCie10} {principal.Descripcion}".Trim();
        return texto.Length <= 250 ? texto : texto[..250];
    }

    /// <summary>
    /// Total de camas libres (Piso no separa por servicio: cualquier cama libre recibe ambos).
    /// Acepta el sobre oficial {"data": {"type": "camas", "attributes": [...]}} de Piso,
    /// además de "data" como lista o la lista directa, y cada cama con o sin "attributes".
    /// </summary>
    public static DisponibilidadPisoDto ContarCamasLibres(JsonElement json)
    {
        var lista = ExtraerListaCamas(json);

        if (lista.ValueKind != JsonValueKind.Array)
        {
            return new DisponibilidadPisoDto(0, []);
        }

        var camas = new List<CamaLibreDto>();
        foreach (var item in lista.EnumerateArray())
        {
            var atributos = item.ValueKind == JsonValueKind.Object && item.TryGetProperty("attributes", out var attr) ? attr : item;
            if (atributos.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            var estado = LeerTexto(atributos, "estado");
            if (estado is not null && !string.Equals(estado, "LIBRE", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            camas.Add(new CamaLibreDto(LeerTexto(atributos, "habitacion"), LeerTexto(atributos, "cama")));
        }

        return new DisponibilidadPisoDto(camas.Count, camas);
    }

    private static JsonElement ExtraerListaCamas(JsonElement json)
    {
        if (json.ValueKind == JsonValueKind.Array)
        {
            return json;
        }

        if (json.ValueKind != JsonValueKind.Object || !json.TryGetProperty("data", out var data))
        {
            return default;
        }

        if (data.ValueKind == JsonValueKind.Array)
        {
            return data;
        }

        if (data.ValueKind == JsonValueKind.Object &&
            data.TryGetProperty("attributes", out var attributes) &&
            attributes.ValueKind == JsonValueKind.Array)
        {
            return attributes;
        }

        return default;
    }

    private static string? LeerTexto(JsonElement objeto, string nombre)
    {
        var valor = objeto.EnumerateObject()
            .Where(propiedad => string.Equals(propiedad.Name, nombre, StringComparison.OrdinalIgnoreCase))
            .Select(propiedad => (JsonElement?)propiedad.Value)
            .FirstOrDefault();

        return valor?.ValueKind switch
        {
            JsonValueKind.String => valor.Value.GetString(),
            JsonValueKind.Number => valor.Value.GetRawText(),
            _ => null
        };
    }

    private static CamaAsignadaDto? DescribirCama(AtributosReserva a)
    {
        var habitacion = Texto(a.Habitacion);
        var cama = Texto(a.Cama);
        if (habitacion is null && cama is null)
        {
            return null;
        }

        string clave;
        if (habitacion is not null && cama is not null)
        {
            clave = $"Habitación {habitacion} · Cama {cama}";
        }
        else if (habitacion is not null)
        {
            clave = $"Habitación {habitacion}";
        }
        else
        {
            clave = $"Cama {cama}";
        }

        return new CamaAsignadaDto(clave, a.Servicio, a.FechaAsignacion);
    }

    /// <summary>habitación y cama pueden venir como número, texto u objeto con "numero"/"codigo".</summary>
    private static string? Texto(JsonElement? valor)
    {
        if (valor is not { } v)
        {
            return null;
        }

        return v.ValueKind switch
        {
            JsonValueKind.String => string.IsNullOrWhiteSpace(v.GetString()) ? null : v.GetString(),
            JsonValueKind.Number => v.GetRawText(),
            JsonValueKind.Object => LeerTexto(v, "numero") ?? LeerTexto(v, "codigo") ?? LeerTexto(v, "nombre"),
            _ => null
        };
    }

    private static string EscribirServicio(ServicioDestinoPiso servicio) =>
        servicio == ServicioDestinoPiso.TerapiaIntensiva ? "TERAPIA_INTENSIVA" : "HOSPITALIZACION";

    private static EstadoSolicitudExternaRegistro MapearEstado(string? estado) => estado?.ToUpperInvariant() switch
    {
        "RECHAZADA" => EstadoSolicitudExternaRegistro.Rechazada,
        "CANCELADA" => EstadoSolicitudExternaRegistro.Cancelada,
        "ASIGNADA" or "PACIENTE_INGRESADO" => EstadoSolicitudExternaRegistro.Atendida,
        _ => EstadoSolicitudExternaRegistro.Enviada
    };

    private sealed record Sobre<T>(DatosSobre<T>? Data);

    private sealed record DatosSobre<T>(string? Type, T? Attributes);

    private sealed record AtributosReserva(
        string? FolioReserva,
        string? FolioReferencia,
        string? Servicio,
        string? Estado,
        string? MotivoRechazo,
        JsonElement? Habitacion,
        JsonElement? Cama,
        DateTime? FechaAsignacion = null);
}
