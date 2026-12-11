using Microsoft.AspNetCore.Authentication;
using Urgencias.Application.Comun.Seguridad;

namespace Urgencias.Web.Seguridad;

/// <summary>
/// JWT de la persona: en la API viene en el encabezado Authorization; en el front se guarda del lado del
/// servidor dentro de la cookie cifrada (SSO o token pegado), nunca en el navegador ni en localStorage.
/// </summary>
public sealed class TokenUsuarioActualHttp : ITokenUsuarioActual
{
    private readonly IHttpContextAccessor _httpContextAccessor;

    public TokenUsuarioActualHttp(IHttpContextAccessor httpContextAccessor)
    {
        _httpContextAccessor = httpContextAccessor;
    }

    public async Task<string?> ObtenerAccessTokenAsync()
    {
        var contexto = _httpContextAccessor.HttpContext;
        if (contexto is null)
        {
            return null;
        }

        var encabezado = contexto.Request.Headers.Authorization.ToString();
        if (encabezado.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            return encabezado["Bearer ".Length..].Trim();
        }

        return await contexto.GetTokenAsync(FrontSeguridadExtensions.EsquemaFront, "access_token");
    }
}
