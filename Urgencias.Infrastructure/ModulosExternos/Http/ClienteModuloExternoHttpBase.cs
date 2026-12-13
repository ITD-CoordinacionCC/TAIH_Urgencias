using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Urgencias.Application.Repositorios;
using Urgencias.Domain.Constantes;
using Urgencias.Domain.Entidades;
using Urgencias.Domain.Enums;

namespace Urgencias.Infrastructure.ModulosExternos.Http;

public sealed record ErrorModuloExterno(string Code, string Detail);

/// <summary>
/// Excepción tipada cuando un módulo externo responde un error HTTP con lista de errores
/// (ya sea lista de textos o lista de objetos { code, detail }).
/// </summary>
public sealed class ModuloExternoHttpException : HttpRequestException
{
    public ModuloExternoHttpException(
        DepartamentoExterno modulo,
        HttpStatusCode statusCode,
        IReadOnlyList<ErrorModuloExterno> errores)
        : base(ConstruirMensaje(modulo, statusCode, errores), null, statusCode)
    {
        Modulo = modulo;
        Errores = errores;
    }

    public DepartamentoExterno Modulo { get; }
    public IReadOnlyList<ErrorModuloExterno> Errores { get; }

    private static string ConstruirMensaje(
        DepartamentoExterno modulo,
        HttpStatusCode statusCode,
        IReadOnlyList<ErrorModuloExterno> errores)
    {
        if (errores.Count == 0)
        {
            return $"El módulo '{modulo}' respondió HTTP {(int)statusCode}.";
        }

        var resumen = string.Join("; ", errores.Select(e =>
            string.IsNullOrWhiteSpace(e.Code) ? e.Detail : $"[{e.Code}] {e.Detail}"));

        return $"El módulo '{modulo}' respondió HTTP {(int)statusCode}: {resumen}";
    }
}

/// <summary>
/// Cliente HTTP base de salida para todos los módulos del hospital (Quirófano, Banco de Sangre,
/// Farmacia, Almacén, Trabajo Social, Expediente Clínico, Imagenología, Piso).
///
/// Cumple CONTRATO-HOSPITAL.md:
/// 1. Token Bearer automático con caché y reintento único en HTTP 401.
/// 2. Timeout estricto de 5 segundos por intento; si falla, queda en estado PENDIENTE para reintento.
/// 3. Reintentos reutilizan el mismo UidOrigen (idempotencia) y envían moduloOrigen = URG.
/// 4. Persiste en la colección común "solicitudes_externas" ANTES de enviar.
/// 5. Lee errores de respuesta en los DOS formatos del hospital:
///    - Lista de textos: ["error 1", "error 2"] o {"errors": ["error 1"]}
///    - Lista de objetos: [{"code": "...", "detail": "..."}] o {"errors": [{"code": "...", "detail": "..."}]}
/// </summary>
public abstract class ClienteModuloExternoHttpBase
{
    public const string NombreHttpClientSalida = "ModulosExternosSalida";

    protected static readonly JsonSerializerOptions JsonOpciones = new(JsonSerializerDefaults.Web);

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IGestorTokenModuloExterno _gestorToken;
    private readonly ISolicitudExternaRepositorio _solicitudRepositorio;
    private readonly IOptionsMonitor<OpcionesModulosExternos> _opciones;
    private readonly ILogger _logger;

    protected ClienteModuloExternoHttpBase(
        DepartamentoExterno modulo,
        IHttpClientFactory httpClientFactory,
        IGestorTokenModuloExterno gestorToken,
        ISolicitudExternaRepositorio solicitudRepositorio,
        IOptionsMonitor<OpcionesModulosExternos> opciones,
        ILogger logger)
    {
        Modulo = modulo;
        _httpClientFactory = httpClientFactory;
        _gestorToken = gestorToken;
        _solicitudRepositorio = solicitudRepositorio;
        _opciones = opciones;
        _logger = logger;
    }

    public DepartamentoExterno Modulo { get; }

    /// <summary>
    /// Guarda la solicitud en MongoDB ANTES de enviarla, ejecuta el POST con timeout de 5s y reintentos
    /// reutilizando el mismo UidOrigen, y actualiza el registro con el folio/estado devuelto.
    /// </summary>
    protected async Task<(SolicitudExternaRegistro Registro, TRespuesta? Respuesta)> EnviarConRegistroPrevioAsync<TPayload, TRespuesta>(
        SolicitudExternaRegistro registroInicial,
        string rutaRelativa,
        TPayload payload,
        Func<TRespuesta, (string? FolioExterno, EstadoSolicitudExternaRegistro Estado, string? EstadoExternoOriginal)> mapearRespuesta,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(registroInicial);

        // 1. Guardar ANTES de enviar (si ya existe el mismo UidOrigen, reutiliza el registro).
        var registro = await _solicitudRepositorio.ObtenerOCrearAntesDeEnviarAsync(registroInicial, cancellationToken);

        try
        {
            var respuesta = await EjecutarConReintentoAsync<TRespuesta>(
                () =>
                {
                    var req = new HttpRequestMessage(HttpMethod.Post, ConstruirUri(rutaRelativa))
                    {
                        Content = JsonContent.Create(payload, options: JsonOpciones)
                    };
                    req.Headers.TryAddWithoutValidation("Idempotency-Key", registro.UidOrigen.ToString("D"));
                    req.Headers.TryAddWithoutValidation("X-Modulo-Origen", RolesUrgencias.CodigoModuloUrgencias);
                    return req;
                },
                cancellationToken);

            var (folioExterno, estado, estadoOriginal) = mapearRespuesta(respuesta);
            var ahora = DateTimeOffset.UtcNow;

            await _solicitudRepositorio.RegistrarResultadoEnvioAsync(
                registro.Id,
                folioExterno,
                estado,
                estadoOriginal,
                ultimoError: null,
                fechaIntentoUtc: ahora,
                cancellationToken);

            registro.FolioExterno = folioExterno ?? registro.FolioExterno;
            registro.Estado = estado;
            registro.EstadoExternoOriginal = estadoOriginal;
            registro.UltimoError = null;
            registro.Intentos++;
            registro.FechaUltimoIntentoUtc = ahora;

            return (registro, respuesta);
        }
        catch (Exception ex) when (ex is HttpRequestException or TimeoutException or TaskCanceledException)
        {
            var ahora = DateTimeOffset.UtcNow;
            var mensajeError = TruncarError(ex.Message);

            // Regla CONTRATO-HOSPITAL.md: si no responde en 5s o hay fallo transitorio, queda PENDIENTE para reintento.
            var estadoFallo = ex is ModuloExternoHttpException { StatusCode: >= HttpStatusCode.BadRequest and < HttpStatusCode.InternalServerError } httpEx
                              && httpEx.StatusCode is not HttpStatusCode.RequestTimeout and not HttpStatusCode.TooManyRequests
                ? EstadoSolicitudExternaRegistro.Rechazada
                : EstadoSolicitudExternaRegistro.Pendiente;

            await _solicitudRepositorio.RegistrarResultadoEnvioAsync(
                registro.Id,
                folioExterno: null,
                estadoFallo,
                estadoExternoOriginal: null,
                ultimoError: mensajeError,
                fechaIntentoUtc: ahora,
                cancellationToken);

            registro.Estado = estadoFallo;
            registro.UltimoError = mensajeError;
            registro.Intentos++;
            registro.FechaUltimoIntentoUtc = ahora;

            throw;
        }
    }

    /// <summary>
    /// Ejecuta una consulta GET contra el módulo externo con token, timeout de 5s y reintentos.
    /// Devuelve default(TRespuesta) si el módulo responde 404 Not Found.
    /// </summary>
    protected async Task<TRespuesta?> ConsultarGetAsync<TRespuesta>(
        string rutaRelativa,
        CancellationToken cancellationToken = default)
    {
        return await EjecutarConReintentoAsync<TRespuesta?>(
            () =>
            {
                var req = new HttpRequestMessage(HttpMethod.Get, ConstruirUri(rutaRelativa));
                req.Headers.TryAddWithoutValidation("X-Modulo-Origen", RolesUrgencias.CodigoModuloUrgencias);
                return req;
            },
            cancellationToken,
            permitirNotFound: true);
    }

    /// <summary>
    /// Parsea errores devueltos por otros módulos del hospital soportando ambos formatos:
    /// 1) Lista de textos: ["err1", "err2"] o {"errors": ["err1"]}
    /// 2) Lista de objetos: [{"code": "...", "detail": "..."}] o {"errors": [{"code": "...", "detail": "..."}]}
    /// </summary>
    public static IReadOnlyList<ErrorModuloExterno> ParsearErroresJson(string? contenidoJson)
    {
        if (string.IsNullOrWhiteSpace(contenidoJson))
        {
            return Array.Empty<ErrorModuloExterno>();
        }

        try
        {
            using var doc = JsonDocument.Parse(contenidoJson);
            var root = doc.RootElement;

            if (root.ValueKind == JsonValueKind.Array)
            {
                return ExtraerDeArreglo(root);
            }

            if (root.ValueKind == JsonValueKind.Object)
            {
                foreach (var nombreProp in new[] { "errors", "errores" })
                {
                    if (TryGetPropertyIgnoreCase(root, nombreProp, out var arr) && arr.ValueKind == JsonValueKind.Array)
                    {
                        return ExtraerDeArreglo(arr);
                    }
                }

                // Fallback ProblemDetails ({ title, detail }) o ({ code, detail/message })
                var code = LeerCadenaPropiedad(root, "code", "codigo") ?? string.Empty;
                var detail = LeerCadenaPropiedad(root, "detail", "mensaje", "message", "error", "title");
                if (!string.IsNullOrWhiteSpace(detail))
                {
                    return [new ErrorModuloExterno(code, detail)];
                }
            }
        }
        catch (JsonException)
        {
            // Texto plano no JSON
        }

        return [new ErrorModuloExterno(string.Empty, TruncarError(contenidoJson))];
    }

    protected async Task<TRespuesta> EjecutarConReintentoAsync<TRespuesta>(
        Func<HttpRequestMessage> crearSolicitud,
        CancellationToken cancellationToken,
        bool permitirNotFound = false)
    {
        var config = _opciones.CurrentValue.ObtenerPara(Modulo);
        var timeoutPorIntento = config.ObtenerTimeoutEfectivo();
        var maxReintentos = config.ObtenerReintentosEfectivos();
        var client = _httpClientFactory.CreateClient(NombreHttpClientSalida);

        var yaRenovoTokenEn401 = false;
        var intento = 0;

        while (intento <= maxReintentos)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var token = await _gestorToken.ObtenerTokenAsync(Modulo, cancellationToken);
            using var solicitud = crearSolicitud();

            if (!string.IsNullOrWhiteSpace(token))
            {
                solicitud.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            }

            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(timeoutPorIntento);

            try
            {
                using var respuesta = await client.SendAsync(solicitud, timeoutCts.Token);

                // Si el token expiró o fue revocado, lo invalidamos y reintentamos una vez con token nuevo.
                if (respuesta.StatusCode == HttpStatusCode.Unauthorized && !yaRenovoTokenEn401)
                {
                    yaRenovoTokenEn401 = true;
                    _gestorToken.InvalidarToken(Modulo);
                    continue;
                }

                if (permitirNotFound && respuesta.StatusCode == HttpStatusCode.NotFound)
                {
                    return default!;
                }

                if (EsCodigoTransitorio(respuesta.StatusCode) && intento < maxReintentos)
                {
                    _logger.LogWarning(
                        "Respuesta transitoria HTTP {StatusCode} del módulo {Modulo} (intento {Intento}/{Max}). Reintentando...",
                        (int)respuesta.StatusCode, Modulo, intento + 1, maxReintentos + 1);

                    await EsperarBackoffAsync(intento, cancellationToken);
                    intento++;
                    continue;
                }

                if (!respuesta.IsSuccessStatusCode)
                {
                    var cuerpoError = await respuesta.Content.ReadAsStringAsync(timeoutCts.Token);
                    var errores = ParsearErroresJson(cuerpoError);
                    throw new ModuloExternoHttpException(Modulo, respuesta.StatusCode, errores);
                }

                var cuerpo = await respuesta.Content.ReadFromJsonAsync<TRespuesta>(JsonOpciones, timeoutCts.Token);
                return cuerpo!;
            }
            catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested)
            {
                if (intento < maxReintentos)
                {
                    _logger.LogWarning(
                        ex,
                        "Timeout de {Timeout}s llamando a {Modulo} (intento {Intento}/{Max}). Reintentando...",
                        timeoutPorIntento.TotalSeconds, Modulo, intento + 1, maxReintentos + 1);

                    await EsperarBackoffAsync(intento, cancellationToken);
                    intento++;
                    continue;
                }

                throw new TimeoutException(
                    $"Se agotó el tiempo máximo ({timeoutPorIntento.TotalSeconds}s) esperando respuesta del módulo '{Modulo}'.",
                    ex);
            }
            catch (HttpRequestException ex) when (ex is not ModuloExternoHttpException && intento < maxReintentos)
            {
                await EsperarBackoffAsync(intento, cancellationToken);
                intento++;
            }
        }

        throw new HttpRequestException($"No se pudo completar la comunicación con el módulo '{Modulo}'.");
    }

    private Uri ConstruirUri(string rutaRelativa)
    {
        var baseUri = new Uri(_opciones.CurrentValue.ObtenerPara(Modulo).BaseUrl, UriKind.Absolute);
        return new Uri(baseUri, rutaRelativa);
    }

    private static IReadOnlyList<ErrorModuloExterno> ExtraerDeArreglo(JsonElement arreglo)
    {
        var lista = new List<ErrorModuloExterno>();
        foreach (var item in arreglo.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.String)
            {
                var texto = item.GetString();
                if (!string.IsNullOrWhiteSpace(texto))
                {
                    lista.Add(new ErrorModuloExterno(string.Empty, texto));
                }
            }
            else if (item.ValueKind == JsonValueKind.Object)
            {
                var code = LeerCadenaPropiedad(item, "code", "codigo") ?? string.Empty;
                var detail = LeerCadenaPropiedad(item, "detail", "mensaje", "message", "error") ?? item.GetRawText();
                lista.Add(new ErrorModuloExterno(code, detail));
            }
        }

        return lista;
    }

    private static bool TryGetPropertyIgnoreCase(JsonElement obj, string nombre, out JsonElement valor)
    {
        var encontrada = obj
            .EnumerateObject()
            .FirstOrDefault(p => string.Equals(p.Name, nombre, StringComparison.OrdinalIgnoreCase));

        if (encontrada.Value.ValueKind != JsonValueKind.Undefined)
        {
            valor = encontrada.Value;
            return true;
        }

        valor = default;
        return false;
    }

    private static string? LeerCadenaPropiedad(JsonElement obj, params string[] nombres)
    {
        foreach (var nombre in nombres)
        {
            if (TryGetPropertyIgnoreCase(obj, nombre, out var val) && val.ValueKind == JsonValueKind.String)
            {
                var s = val.GetString();
                if (!string.IsNullOrWhiteSpace(s))
                {
                    return s;
                }
            }
        }

        return null;
    }

    private static bool EsCodigoTransitorio(HttpStatusCode statusCode) =>
        statusCode == HttpStatusCode.RequestTimeout ||
        statusCode == HttpStatusCode.TooManyRequests ||
        (int)statusCode >= 500;

    private static Task EsperarBackoffAsync(int intento, CancellationToken cancellationToken)
    {
        var esperaMs = 150 * (intento + 1);
        return Task.Delay(esperaMs, cancellationToken);
    }

    private static string TruncarError(string? error)
    {
        if (string.IsNullOrWhiteSpace(error))
        {
            return "Error desconocido de comunicación.";
        }

        return error.Length <= 400 ? error : error[..400];
    }
}
