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
/// Cliente HTTP real de Trabajo Social (equipo 4), alineado al contrato real de TAIH_TrabajoSocial:
/// - GET  /api/trabajo-social/pacientes/{uuid}/derechohabiencia (sobre data.attributes; 404 = NoRegistrado)
/// - POST /api/externa/v1/avisos (sobre data.attributes, idempotente por claveOrigen, responde folioAviso)
/// Los consultorios pertenecen a Urgencias (catálogo local de respaldo).
/// </summary>
public sealed class TrabajoSocialClienteHttp : ClienteModuloExternoHttpBase, ITrabajoSocialCliente
{
    private static readonly IReadOnlyList<ConsultorioDisponibleDto> ConsultoriosLocalesUrgencias =
    [
        new("CONS-REANIM", "Sala de Reanimación", "Choque", "MED-001", "Dra. Sofía Herrera", true, 2),
        new("CONS-01", "Consultorio 1", "Urgencias Adultos", "MED-002", "Dr. Carlos Mendoza", true, 3),
        new("CONS-02", "Consultorio 2", "Urgencias Adultos", "MED-003", "Dra. Laura Morales", true, 3),
        new("CONS-03", "Consultorio 3", "Urgencias Pediatría", "MED-004", "Dr. Javier Ríos", true, 2)
    ];

    public TrabajoSocialClienteHttp(
        IHttpClientFactory httpClientFactory,
        IGestorTokenModuloExterno gestorToken,
        ISolicitudExternaRepositorio solicitudRepositorio,
        IOptionsMonitor<OpcionesModulosExternos> opciones,
        ILogger<TrabajoSocialClienteHttp> logger)
        : base(
            DepartamentoExterno.TrabajoSocial,
            httpClientFactory,
            gestorToken,
            solicitudRepositorio,
            opciones,
            logger)
    {
    }

    public Task<IReadOnlyList<ConsultorioDisponibleDto>> ObtenerConsultoriosDisponiblesAsync(
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(ConsultoriosLocalesUrgencias);
    }

    public async Task<ResultadoDerechohabienciaExterno> ValidarDerechohabienciaAsync(
        Guid pacienteUuid,
        CancellationToken cancellationToken = default)
    {
        var json = await ConsultarGetAsync<JsonElement?>(
            $"/api/trabajo-social/pacientes/{pacienteUuid:D}/derechohabiencia",
            cancellationToken);

        if (json is null || json.Value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
        {
            return new ResultadoDerechohabienciaExterno(
                pacienteUuid,
                EstadoDerechohabiencia.NoRegistrado,
                null,
                "Paciente no registrado en Trabajo Social (404).");
        }

        var nodo = ExtraerAtributos(json.Value);
        var estadoTexto = LeerTexto(nodo, "estado", "estatus", "derechohabiencia") ?? string.Empty;
        var tipo = LeerTexto(nodo, "tipoDerechohabiente", "tipo", "institucion");
        var motivo = LeerTexto(nodo, "motivoDetalle", "motivo", "detalle");

        var estado = estadoTexto.Trim().ToUpperInvariant() switch
        {
            "VIGENTE" or "ACTIVO" => EstadoDerechohabiencia.Vigente,
            "NOVIGENTE" or "NO_VIGENTE" or "VENCIDO" or "INACTIVO" => EstadoDerechohabiencia.Vencido,
            _ => EstadoDerechohabiencia.NoRegistrado
        };

        return new ResultadoDerechohabienciaExterno(pacienteUuid, estado, tipo, motivo);
    }

    public async Task<AcuseNotificacionTrabajoSocial> EnviarNotificacionAsync(
        SolicitudNotificacionTrabajoSocial solicitud,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(solicitud);

        var uidOrigen = Guid.NewGuid();
        var registro = new SolicitudExternaRegistro
        {
            ModuloOrigen = RolesUrgencias.CodigoModuloUrgencias,
            Modulo = DepartamentoExterno.TrabajoSocial,
            UidOrigen = uidOrigen,
            PacienteUuid = solicitud.PacienteUuid,
            FolioIngreso = solicitud.FolioIngreso,
            Estado = EstadoSolicitudExternaRegistro.Pendiente
        };

        var ahoraUtc = DateTime.UtcNow;
        var payload = new
        {
            data = new
            {
                type = "aviso",
                attributes = new
                {
                    moduloOrigen = RolesUrgencias.CodigoModuloUrgencias,
                    claveOrigen = uidOrigen.ToString("D"),
                    folioReferencia = solicitud.FolioIngreso,
                    tipoAviso = MapearTipoAviso(solicitud.Tipo),
                    pacienteUuid = solicitud.PacienteUuid?.ToString("D"),
                    motivo = AcortarMotivo(solicitud.Motivo),
                    descripcion = $"Enviado por {solicitud.EnviadoPor}: {solicitud.Motivo}",
                    fechaAviso = HoraMexico.Formatear(ahoraUtc),
                    fechaDefuncion = solicitud.Tipo == TipoNotificacionTrabajoSocial.Defuncion
                        ? HoraMexico.Formatear(ahoraUtc)
                        : null,
                    requiereMinisterioPublico = solicitud.RequiereAvisoMinisterioPublico
                }
            }
        };

        var (_, respuestaJson) = await EnviarConRegistroPrevioAsync<object, JsonElement>(
            registro,
            "/api/externa/v1/avisos",
            payload,
            json =>
            {
                var nodo = ExtraerAtributos(json);
                var folio = LeerTexto(nodo, "folioAviso", "folioSolicitud", "folioNotificacion", "folio")
                    ?? $"TS-{uidOrigen:N}"[..16];
                var estadoExterno = LeerTexto(nodo, "estado") ?? "RECIBIDO";
                return (folio, EstadoSolicitudExternaRegistro.Enviada, estadoExterno);
            },
            cancellationToken);

        var atributos = ExtraerAtributos(respuestaJson);
        var folioFinal = LeerTexto(atributos, "folioAviso", "folioSolicitud", "folioNotificacion", "folio")
            ?? registro.FolioExterno
            ?? string.Empty;

        return new AcuseNotificacionTrabajoSocial(folioFinal, DateTimeOffset.UtcNow);
    }

    public const int MaxLongitudMotivo = 60;

    /// <summary>
    /// La columna dbo.ts_aviso_externo.motivo en Trabajo Social es VARCHAR(60);
    /// el texto completo siempre viaja en descripcion (VARCHAR(1000)).
    /// </summary>
    public static string AcortarMotivo(string? motivo)
    {
        if (string.IsNullOrWhiteSpace(motivo))
        {
            return string.Empty;
        }

        var limpio = motivo.Trim();
        return limpio.Length <= MaxLongitudMotivo ? limpio : limpio[..MaxLongitudMotivo].TrimEnd();
    }

    public static string MapearTipoAviso(TipoNotificacionTrabajoSocial tipo) => tipo switch
    {
        TipoNotificacionTrabajoSocial.RechazoDerechohabiencia => "RECHAZO_INGRESO",
        TipoNotificacionTrabajoSocial.PacienteNoIdentificado => "PACIENTE_NO_IDENTIFICADO",
        TipoNotificacionTrabajoSocial.PacienteSinResponsable => "SIN_RESPONSABLE",
        TipoNotificacionTrabajoSocial.PacienteVulnerable => "PACIENTE_VULNERABLE",
        TipoNotificacionTrabajoSocial.Defuncion => "DEFUNCION",
        TipoNotificacionTrabajoSocial.CasoMedicoLegal => "CASO_MEDICO_LEGAL",
        _ => "RECHAZO_INGRESO"
    };

    private static JsonElement ExtraerAtributos(JsonElement raiz)
    {
        if (raiz.ValueKind == JsonValueKind.Object &&
            IntentarObtenerPropiedad(raiz, "data", out var data) &&
            data.ValueKind == JsonValueKind.Object)
        {
            if (IntentarObtenerPropiedad(data, "attributes", out var attrs) && attrs.ValueKind == JsonValueKind.Object)
            {
                return attrs;
            }

            return data;
        }

        return raiz;
    }

    private static bool IntentarObtenerPropiedad(JsonElement obj, string nombre, out JsonElement valor)
    {
        if (obj.ValueKind == JsonValueKind.Object)
        {
            var match = obj.EnumerateObject()
                .FirstOrDefault(p => string.Equals(p.Name, nombre, StringComparison.OrdinalIgnoreCase));

            if (match.Value.ValueKind != JsonValueKind.Undefined)
            {
                valor = match.Value;
                return true;
            }
        }

        valor = default;
        return false;
    }

    private static string? LeerTexto(JsonElement obj, params string[] nombres)
    {
        foreach (var nombre in nombres)
        {
            if (IntentarObtenerPropiedad(obj, nombre, out var val) && val.ValueKind == JsonValueKind.String)
            {
                var texto = val.GetString();
                if (!string.IsNullOrWhiteSpace(texto))
                {
                    return texto;
                }
            }
        }

        return null;
    }
}
