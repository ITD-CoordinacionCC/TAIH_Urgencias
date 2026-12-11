using System.Collections.Concurrent;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Urgencias.Domain.Enums;

namespace Urgencias.Infrastructure.ModulosExternos.Http;

/// <summary>
/// Pide el token de cada módulo con client_id y client_secret, lo guarda en caché en memoria
/// y lo renueva automáticamente antes de que expire (con bloqueo por módulo para evitar
/// múltiples peticiones simultáneas de token bajo alta carga).
/// </summary>
public sealed class GestorTokenModuloExterno : IGestorTokenModuloExterno
{
    public const string NombreHttpClientTokens = "ModulosExternosTokens";

    private static readonly TimeSpan MargenRenovacion = TimeSpan.FromSeconds(30);
    private static readonly JsonSerializerOptions JsonOpciones = new(JsonSerializerDefaults.Web);

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IOptionsMonitor<OpcionesModulosExternos> _opciones;
    private readonly ILogger<GestorTokenModuloExterno> _logger;
    private readonly TimeProvider _timeProvider;

    private readonly ConcurrentDictionary<DepartamentoExterno, TokenEnCache> _cache = new();
    private readonly ConcurrentDictionary<DepartamentoExterno, SemaphoreSlim> _semaforos = new();

    public GestorTokenModuloExterno(
        IHttpClientFactory httpClientFactory,
        IOptionsMonitor<OpcionesModulosExternos> opciones,
        ILogger<GestorTokenModuloExterno> logger,
        TimeProvider? timeProvider = null)
    {
        _httpClientFactory = httpClientFactory;
        _opciones = opciones;
        _logger = logger;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    public async Task<string?> ObtenerTokenAsync(
        DepartamentoExterno modulo,
        CancellationToken cancellationToken = default)
    {
        var config = _opciones.CurrentValue.ObtenerPara(modulo);

        // Pruebas entre equipos: un token de servicio entregado a mano (ver OpcionesModuloExterno.TokenFijo).
        if (!string.IsNullOrWhiteSpace(config.TokenFijo))
        {
            return config.TokenFijo.Trim();
        }

        if (string.IsNullOrWhiteSpace(config.TokenUrl))
        {
            return null;
        }

        if (IntentarObtenerDeCache(modulo, out var tokenVigente))
        {
            return tokenVigente;
        }

        var semaforo = _semaforos.GetOrAdd(modulo, _ => new SemaphoreSlim(1, 1));
        await semaforo.WaitAsync(cancellationToken);
        try
        {
            // Doble verificación tras adquirir el semáforo (evita estampida de peticiones bajo carga).
            if (IntentarObtenerDeCache(modulo, out tokenVigente))
            {
                return tokenVigente;
            }

            if (string.IsNullOrWhiteSpace(config.ClientId) || string.IsNullOrWhiteSpace(config.ClientSecret))
            {
                throw new InvalidOperationException(
                    $"Faltan ClientId o ClientSecret en variables de entorno para el módulo '{modulo}'.");
            }

            var nuevoToken = await SolicitarTokenNuevoAsync(modulo, config, cancellationToken);
            _cache[modulo] = nuevoToken;
            return nuevoToken.AccessToken;
        }
        finally
        {
            semaforo.Release();
        }
    }

    public void InvalidarToken(DepartamentoExterno modulo)
    {
        _cache.TryRemove(modulo, out _);
    }

    private bool IntentarObtenerDeCache(DepartamentoExterno modulo, out string token)
    {
        if (_cache.TryGetValue(modulo, out var entrada) &&
            entrada.ExpiraEnUtc > _timeProvider.GetUtcNow().Add(MargenRenovacion))
        {
            token = entrada.AccessToken;
            return true;
        }

        token = string.Empty;
        return false;
    }

    private async Task<TokenEnCache> SolicitarTokenNuevoAsync(
        DepartamentoExterno modulo,
        OpcionesModuloExterno config,
        CancellationToken cancellationToken)
    {
        var baseUri = new Uri(config.BaseUrl, UriKind.Absolute);
        var tokenUri = Uri.TryCreate(config.TokenUrl, UriKind.Absolute, out var absoluta)
            ? absoluta
            : new Uri(baseUri, config.TokenUrl);

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(config.ObtenerTimeoutEfectivo());

        using var solicitud = new HttpRequestMessage(HttpMethod.Post, tokenUri);

        if (config.TokenComoJson)
        {
            solicitud.Content = JsonContent.Create(new
            {
                client_id = config.ClientId,
                client_secret = config.ClientSecret,
                grant_type = "client_credentials",
                scope = config.Scope
            });
        }
        else
        {
            var campos = new List<KeyValuePair<string, string>>
            {
                new("grant_type", "client_credentials"),
                new("client_id", config.ClientId),
                new("client_secret", config.ClientSecret)
            };

            if (!string.IsNullOrWhiteSpace(config.Scope))
            {
                campos.Add(new("scope", config.Scope));
            }

            solicitud.Content = new FormUrlEncodedContent(campos);
        }

        var client = _httpClientFactory.CreateClient(NombreHttpClientTokens);
        using var respuesta = await client.SendAsync(solicitud, timeoutCts.Token);

        if (!respuesta.IsSuccessStatusCode)
        {
            _logger.LogWarning(
                "Error al solicitar token para módulo {Modulo}. Código HTTP: {StatusCode}",
                modulo, (int)respuesta.StatusCode);

            throw new HttpRequestException(
                $"No fue posible obtener el token del módulo '{modulo}'. HTTP {(int)respuesta.StatusCode}.",
                null,
                respuesta.StatusCode);
        }

        var cuerpo = await respuesta.Content.ReadFromJsonAsync<JsonElement>(JsonOpciones, timeoutCts.Token);

        // Acepta OAuth2 plano (access_token / token / expires_in) y el sobre del contrato general
        // { "data": { "attributes": { "accessToken", "expiresIn" } } } que usan Quirófano y Seguridad.
        var (accessToken, expiresIn) = LeerToken(cuerpo);
        if (string.IsNullOrWhiteSpace(accessToken))
        {
            throw new InvalidOperationException($"El módulo '{modulo}' no devolvió access_token ni token.");
        }

        var vidaSegundos = expiresIn is > 0 ? expiresIn.Value : 300;
        var expiraEn = _timeProvider.GetUtcNow().AddSeconds(vidaSegundos);

        _logger.LogInformation(
            "Token obtenido y almacenado en caché para módulo {Modulo} (expira en {Segundos}s).",
            modulo, vidaSegundos);

        return new TokenEnCache(accessToken, expiraEn);
    }

    private sealed record TokenEnCache(string AccessToken, DateTimeOffset ExpiraEnUtc);

    private static (string? Token, int? ExpiresIn) LeerToken(JsonElement cuerpo)
    {
        if (cuerpo.ValueKind != JsonValueKind.Object)
        {
            return (null, null);
        }

        var origen = cuerpo;
        if (cuerpo.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Object &&
            data.TryGetProperty("attributes", out var atributos) && atributos.ValueKind == JsonValueKind.Object)
        {
            origen = atributos;
        }

        var token = LeerTexto(origen, "access_token") ?? LeerTexto(origen, "accessToken") ?? LeerTexto(origen, "token");
        var expira = LeerEntero(origen, "expires_in") ?? LeerEntero(origen, "expiresIn");
        return (token, expira);
    }

    private static string? LeerTexto(JsonElement obj, string nombre) =>
        obj.TryGetProperty(nombre, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static int? LeerEntero(JsonElement obj, string nombre) =>
        obj.TryGetProperty(nombre, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var n) ? n : null;
}
