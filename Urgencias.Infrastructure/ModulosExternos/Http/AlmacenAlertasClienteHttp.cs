using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Urgencias.Application.ModulosExternos;
using Urgencias.Application.Repositorios;
using Urgencias.Domain.Constantes;
using Urgencias.Domain.Enums;

namespace Urgencias.Infrastructure.ModulosExternos.Http;

/// <summary>
/// Cliente HTTP de las alertas de insumos de Almacén (equipo 6), rutas confirmadas el 10 dic.
/// - El GET usa la base (token de servicio de Urgencias, 5 s, reintentos).
/// - El acuse va con el JWT de la PERSONA que confirma, no con el token de servicio: Almacén valida que el
///   personalUuid del cuerpo sea el mismo del token. Por eso no reintenta con otro token.
/// </summary>
public sealed class AlmacenAlertasClienteHttp : ClienteModuloExternoHttpBase, IAlmacenAlertasCliente
{
    public const string RutaAlertas = "/api/alertas-insumos?moduloDestino=URG&estado=PENDIENTE";

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IOptionsMonitor<OpcionesModulosExternos> _opciones;

    public AlmacenAlertasClienteHttp(
        IHttpClientFactory httpClientFactory,
        IGestorTokenModuloExterno gestorToken,
        ISolicitudExternaRepositorio solicitudRepositorio,
        IOptionsMonitor<OpcionesModulosExternos> opciones,
        ILogger<AlmacenAlertasClienteHttp> logger)
        : base(DepartamentoExterno.Almacen, httpClientFactory, gestorToken, solicitudRepositorio, opciones, logger)
    {
        _httpClientFactory = httpClientFactory;
        _opciones = opciones;
    }

    public async Task<IReadOnlyList<AlertaInsumoDto>> ListarAlertasPendientesAsync(CancellationToken cancellationToken = default)
    {
        var json = await ConsultarGetAsync<JsonElement>(RutaAlertas, cancellationToken);
        return LeerAlertas(json);
    }

    public async Task AcusarAlertaAsync(
        string alertaId,
        Guid personalUuid,
        string? tokenUsuario,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(tokenUsuario))
        {
            // Sin JWT de la persona, Almacén responderá 401: se avisa sin llamar.
            throw new HttpRequestException("La sesión no tiene token de Seguridad.", null, HttpStatusCode.Unauthorized);
        }

        var config = _opciones.CurrentValue.ObtenerPara(DepartamentoExterno.Almacen);
        var uri = new Uri(new Uri(config.BaseUrl, UriKind.Absolute), $"/api/alertas-insumos/{Uri.EscapeDataString(alertaId)}/acuse");

        using var solicitud = new HttpRequestMessage(HttpMethod.Post, uri)
        {
            Content = JsonContent.Create(new { personalUuid = personalUuid.ToString("D") })
        };
        solicitud.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tokenUsuario);
        solicitud.Headers.TryAddWithoutValidation("X-Modulo-Origen", RolesUrgencias.CodigoModuloUrgencias);

        using var limite = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limite.CancelAfter(TimeSpan.FromSeconds(Math.Clamp(config.TimeoutSegundos, 1, 5)));

        var client = _httpClientFactory.CreateClient(NombreHttpClientSalida);
        using var respuesta = await client.SendAsync(solicitud, limite.Token);

        if (!respuesta.IsSuccessStatusCode)
        {
            var cuerpo = await respuesta.Content.ReadAsStringAsync(limite.Token);
            throw new ModuloExternoHttpException(DepartamentoExterno.Almacen, respuesta.StatusCode, ParsearErroresJson(cuerpo));
        }
    }

    /// <summary>
    /// Lee la lista de alertas: acepta [] directo o {"data": [...]}, cada alerta con o sin "attributes",
    /// y el insumo como texto u objeto (nombre/descripcion/clave).
    /// </summary>
    public static IReadOnlyList<AlertaInsumoDto> LeerAlertas(JsonElement json)
    {
        var lista = json.ValueKind switch
        {
            JsonValueKind.Array => json,
            JsonValueKind.Object when json.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Array => data,
            _ => default
        };

        if (lista.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var alertas = new List<AlertaInsumoDto>();
        foreach (var item in lista.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            var atributos = item.TryGetProperty("attributes", out var attr) && attr.ValueKind == JsonValueKind.Object ? attr : item;
            var id = Texto(atributos, "alertaId") ?? Texto(atributos, "id") ?? Texto(item, "id");
            if (string.IsNullOrWhiteSpace(id))
            {
                continue;
            }

            var insumo = LeerInsumo(atributos);
            var disponibilidad = LeerDisponibilidad(atributos);

            DateTime? fecha = DateTime.TryParse(
                Texto(atributos, "fechaDeteccion"), CultureInfo.InvariantCulture, DateTimeStyles.None, out var f) ? f : null;

            alertas.Add(new AlertaInsumoDto(id, insumo ?? "Insumo sin nombre", disponibilidad, fecha));
        }

        return alertas;
    }

    /// <summary>El insumo puede venir como objeto (nombre/descripción/clave), como texto, o en campos sueltos.</summary>
    private static string? LeerInsumo(JsonElement atributos)
    {
        if (Propiedad(atributos, "insumo") is not { } insumo)
        {
            return Texto(atributos, "nombreInsumo") ?? Texto(atributos, "claveInsumo");
        }

        return insumo.ValueKind == JsonValueKind.Object
            ? Texto(insumo, "nombre") ?? Texto(insumo, "descripcion") ?? Texto(insumo, "clave")
            : Valor(insumo);
    }

    /// <summary>La disponibilidad puede venir como objeto (cantidad, unidad, estado) o como texto.</summary>
    private static string? LeerDisponibilidad(JsonElement atributos)
    {
        if (Propiedad(atributos, "disponibilidad") is not { } disponibilidad)
        {
            return null;
        }

        if (disponibilidad.ValueKind != JsonValueKind.Object)
        {
            return Valor(disponibilidad);
        }

        var partes = new[] { Texto(disponibilidad, "cantidad"), Texto(disponibilidad, "unidad"), Texto(disponibilidad, "estado") };
        return string.Join(" ", partes.Where(t => !string.IsNullOrWhiteSpace(t)));
    }

    private static JsonElement? Propiedad(JsonElement objeto, string nombre)
    {
        return objeto.EnumerateObject()
            .Where(propiedad => string.Equals(propiedad.Name, nombre, StringComparison.OrdinalIgnoreCase))
            .Select(propiedad => (JsonElement?)propiedad.Value)
            .FirstOrDefault();
    }

    private static string? Texto(JsonElement objeto, string nombre) =>
        objeto.ValueKind == JsonValueKind.Object && Propiedad(objeto, nombre) is { } v ? Valor(v) : null;

    private static string? Valor(JsonElement v) => v.ValueKind switch
    {
        JsonValueKind.String => v.GetString(),
        JsonValueKind.Number => v.GetRawText(),
        JsonValueKind.True => "true",
        JsonValueKind.False => "false",
        _ => null
    };
}
