using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Options;
using Urgencias.Domain.Constantes;
using Urgencias.Web.Front;
using Urgencias.Web.Seguridad;

namespace Urgencias.Web.Pages;

/// <summary>
/// Inicio de sesión del front.
/// - SSO (recomendado por Seguridad v1.3): botón que lleva al login central de Seguridad (OIDC + PKCE).
/// - Token: se pega el JWT de Seguridad; solo si el SSO no está configurado o en Development (pruebas).
/// - Desarrollo: usuarios de prueba por rol, SOLO cuando ASPNETCORE_ENVIRONMENT=Development.
/// </summary>
public sealed class LoginModel : PageModel
{
    private static readonly IReadOnlyDictionary<string, (string Sub, string Nombre, string PersonalUuid)> UsuariosDesarrollo =
        new Dictionary<string, (string, string, string)>(StringComparer.Ordinal)
        {
            [RolesUrgencias.Recepcionista] = ("dev-recepcion", "Recepción (prueba)", "6f1d2c3b-0a4e-4b5f-8c6d-7e8f9a0b1c21"),
            [RolesUrgencias.Enfermeria] = ("dev-enfermeria", "Enfermería (prueba)", "6f1d2c3b-0a4e-4b5f-8c6d-7e8f9a0b1c22"),
            [RolesUrgencias.Medico] = ("dev-medico", "Médico (prueba)", "6f1d2c3b-0a4e-4b5f-8c6d-7e8f9a0b1c23")
        };

    private readonly ValidadorTokenFront _validador;
    private readonly IWebHostEnvironment _entorno;
    private readonly OpcionesSso _sso;

    public LoginModel(ValidadorTokenFront validador, IWebHostEnvironment entorno, IOptions<OpcionesSso> sso)
    {
        _validador = validador;
        _entorno = entorno;
        _sso = sso.Value;
    }

    /// <summary>"sin_acceso" o "sso_fallo" cuando el SSO regresa con error.</summary>
    [BindProperty(SupportsGet = true)]
    public string? Error { get; set; }

    public bool SsoHabilitado => _sso.Habilitado;

    /// <summary>Seguridad pide que las pantallas no reciban credenciales: con SSO, el token pegado solo queda en Development.</summary>
    public bool PermitirToken => !_sso.Habilitado || _entorno.IsDevelopment();

    [BindProperty]
    public string? Token { get; set; }

    [BindProperty(SupportsGet = true)]
    public string? ReturnUrl { get; set; }

    public bool PermitirAccesoDesarrollo => _entorno.IsDevelopment();

    public string? UsuarioConSesion { get; private set; }

    public async Task OnGetAsync()
    {
        if (Error == "sin_acceso")
        {
            ModelState.AddModelError(string.Empty, "Tu usuario no tiene un rol del módulo de Urgencias (o es administrador).");
        }
        else if (Error == "sso_fallo")
        {
            ModelState.AddModelError(string.Empty, "No se pudo completar el inicio de sesión con Seguridad. Intenta de nuevo.");
        }

        var sesion = await HttpContext.AuthenticateAsync(FrontSeguridadExtensions.EsquemaFront);
        if (sesion.Succeeded && sesion.Principal is not null)
        {
            UsuarioConSesion = $"{SesionFront.Nombre(sesion.Principal)} ({SesionFront.Rol(sesion.Principal)})";
        }
    }

    /// <summary>Manda al login central de Seguridad; al volver regresa a ReturnUrl (solo direcciones locales).</summary>
    public IActionResult OnPostSso()
    {
        if (!SsoHabilitado)
        {
            return NotFound();
        }

        var destino = !string.IsNullOrEmpty(ReturnUrl) && Url.IsLocalUrl(ReturnUrl) ? ReturnUrl : Url.Page("/Index");
        return Challenge(new AuthenticationProperties { RedirectUri = destino }, SsoSeguridadExtensions.EsquemaSso);
    }

    public async Task<IActionResult> OnPostTokenAsync()
    {
        if (!PermitirToken)
        {
            return NotFound();
        }

        var resultado = await _validador.ValidarAsync(Token);
        if (!resultado.Exito)
        {
            ModelState.AddModelError(string.Empty, resultado.MensajeError!);
            Token = null;
            return Page();
        }

        await IniciarSesionAsync(resultado.Principal!, resultado.Expira, Token!.Trim());
        return RedirigirSeguro();
    }

    public async Task<IActionResult> OnPostDesarrolloAsync(string? rol)
    {
        if (!PermitirAccesoDesarrollo)
        {
            return NotFound();
        }

        if (rol is null || !UsuariosDesarrollo.TryGetValue(rol, out var usuario))
        {
            ModelState.AddModelError(string.Empty, "Rol de prueba no válido.");
            return Page();
        }

        var identidad = new ClaimsIdentity(
            [
                new Claim("sub", usuario.Sub),
                new Claim("nombre", usuario.Nombre),
                new Claim("rol", rol),
                new Claim("personalUuid", usuario.PersonalUuid),
                new Claim("modulo", RolesUrgencias.CodigoModuloUrgencias)
            ],
            FrontSeguridadExtensions.EsquemaFront,
            "sub",
            "rol");

        await IniciarSesionAsync(new ClaimsPrincipal(identidad), DateTimeOffset.UtcNow.AddHours(1));
        return RedirigirSeguro();
    }

    public async Task<IActionResult> OnPostSalirAsync()
    {
        // Si entró por SSO, también se cierra la sesión central de Seguridad (/connect/logout).
        var entroPorSso = SsoHabilitado &&
            !string.IsNullOrEmpty(await HttpContext.GetTokenAsync(FrontSeguridadExtensions.EsquemaFront, "id_token"));

        await HttpContext.SignOutAsync(FrontSeguridadExtensions.EsquemaFront);

        if (entroPorSso)
        {
            return SignOut(new AuthenticationProperties { RedirectUri = Url.Page("/Login") }, SsoSeguridadExtensions.EsquemaSso);
        }

        return RedirectToPage("/Login");
    }

    private Task IniciarSesionAsync(ClaimsPrincipal principal, DateTimeOffset? expira, string? accessToken = null)
    {
        var propiedades = new AuthenticationProperties
        {
            IsPersistent = false,
            ExpiresUtc = expira ?? DateTimeOffset.UtcNow.AddHours(1),
            AllowRefresh = false
        };

        // El JWT de la persona se guarda dentro de la cookie cifrada (del lado del servidor), igual que con el SSO,
        // para las acciones que otro módulo registra a su nombre (acuse de alertas de Almacén).
        if (!string.IsNullOrWhiteSpace(accessToken))
        {
            propiedades.StoreTokens([new AuthenticationToken { Name = "access_token", Value = accessToken }]);
        }

        return HttpContext.SignInAsync(FrontSeguridadExtensions.EsquemaFront, principal, propiedades);
    }

    // Evita redirecciones abiertas: solo se regresa a direcciones locales.
    private IActionResult RedirigirSeguro() =>
        !string.IsNullOrEmpty(ReturnUrl) && Url.IsLocalUrl(ReturnUrl)
            ? LocalRedirect(ReturnUrl)
            : RedirectToPage("/Index");
}
