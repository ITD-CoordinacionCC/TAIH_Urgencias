using Urgencias.Domain.Enums;

namespace Urgencias.Infrastructure.ModulosExternos.Http;

/// <summary>
/// Configuración de todos los módulos externos del hospital.
/// REGLA DE SEGURIDAD (repositorio público):
/// Las URLs y secretos (ClientId, ClientSecret) se inyectan exclusivamente mediante
/// variables de entorno / archivo .env (que está en .gitignore), NUNCA hardcodeados.
/// </summary>
public sealed class OpcionesModulosExternos
{
    public const string Seccion = "ModulosExternos";

    /// <summary>
    /// Regla CONTRATO-HOSPITAL.md: elegir versión simulada o HTTP real por configuración.
    /// </summary>
    public bool UsarSimulados { get; set; } = true;

    public Dictionary<string, OpcionesModuloExterno> Modulos { get; set; } =
        new(StringComparer.OrdinalIgnoreCase);

    public OpcionesModuloExterno ObtenerPara(DepartamentoExterno modulo)
    {
        var clave = modulo.ToString();
        if (!Modulos.TryGetValue(clave, out var opciones) || string.IsNullOrWhiteSpace(opciones.BaseUrl))
        {
            throw new InvalidOperationException(
                $"No hay configuración BaseUrl para el módulo externo '{clave}'. Defínela en variables de entorno (.env).");
        }

        return opciones;
    }
}

public sealed class OpcionesModuloExterno
{
    /// <summary>URL base configurable del módulo destino (en Docker usar nombre del servicio, nunca localhost).</summary>
    public string BaseUrl { get; set; } = string.Empty;

    /// <summary>Ruta relativa o URL absoluta para obtener token con client_id y client_secret.</summary>
    public string TokenUrl { get; set; } = string.Empty;

    /// <summary>Identificador de cliente otorgado por el módulo destino (vía variable de entorno).</summary>
    public string ClientId { get; set; } = string.Empty;

    /// <summary>Secreto de cliente otorgado por el módulo destino (vía variable de entorno, nunca en git).</summary>
    public string ClientSecret { get; set; } = string.Empty;

    /// <summary>
    /// SOLO PRUEBAS: token de servicio que entrega el otro equipo para probar hoy (dura ~60 min).
    /// Si viene, se usa tal cual en vez de pedirlo a TokenUrl. Va únicamente en el .env, nunca en el repositorio.
    /// </summary>
    public string? TokenFijo { get; set; }

    public string? Scope { get; set; }

    /// <summary>UUID del área solicitante (usado por Almacén; si viene en Urgencias:AreaSolicitanteId se copia aquí).</summary>
    public string? AreaSolicitanteId { get; set; }

    /// <summary>
    /// Si es true envía { client_id, client_secret } como JSON;
    /// si es false usa OAuth2 estándar application/x-www-form-urlencoded.
    /// </summary>
    public bool TokenComoJson { get; set; }

    /// <summary>Tiempo máximo por intento en segundos (límite estricto: máximo 5 segundos).</summary>
    public int TimeoutSegundos { get; set; } = 5;

    /// <summary>Número de reintentos ante errores transitorios (red, timeout, 5xx).</summary>
    public int MaxReintentos { get; set; } = 2;

    public TimeSpan ObtenerTimeoutEfectivo()
    {
        var segundos = Math.Clamp(TimeoutSegundos, 1, 5);
        return TimeSpan.FromSeconds(segundos);
    }

    public int ObtenerReintentosEfectivos() => Math.Clamp(MaxReintentos, 0, 3);
}
