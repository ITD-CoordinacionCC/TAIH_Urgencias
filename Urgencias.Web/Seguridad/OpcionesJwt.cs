namespace Urgencias.Web.Seguridad;

/// <summary>
/// Configuración de validación del token JWT emitido por Seguridad Informática (equipo 2).
/// REGLA DE SEGURIDAD: SigningKey jamás debe ir en código ni en appsettings.json del repo público;
/// se inyecta por variable de entorno (Jwt__SigningKey) o mediante Authority (JWKS).
/// </summary>
public sealed class OpcionesJwt
{
    public const string Seccion = "Jwt";

    /// <summary>URL OIDC/JWKS de Seguridad Informática (opcional, preferida si usan firma asimétrica).</summary>
    public string? Authority { get; set; }

    public string Issuer { get; set; } = "hospital-seguridad";

    public string Audience { get; set; } = "hospital-api";

    /// <summary>Clave simétrica HS256 proporcionada únicamente por variable de entorno (.env).</summary>
    public string? SigningKey { get; set; }

    /// <summary>Exigir HTTPS al consultar Authority/JWKS (en red interna HTTP 5111 se mantiene en false).</summary>
    public bool RequireHttpsMetadata { get; set; } = false;
}
