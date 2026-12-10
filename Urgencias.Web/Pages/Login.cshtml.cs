using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Urgencias.Domain.Constantes;
using Urgencias.Web.Front;
using Urgencias.Web.Seguridad;

namespace Urgencias.Web.Pages;

/// <summary>
/// Inicio de sesión del front.
/// - Normal: se pega el JWT emitido por Seguridad Informática; se valida igual que en la API.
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

    public LoginModel(ValidadorTokenFront validador, IWebHostEnvironment entorno)
    {
        _validador = validador;
        _entorno = entorno;
    }

    [BindProperty]
    public string? Token { get; set; }

    [BindProperty(SupportsGet = true)]
    public string? ReturnUrl { get; set; }

    public bool PermitirAccesoDesarrollo => _entorno.IsDevelopment();

    public string? UsuarioConSesion { get; private set; }

    public async Task OnGetAsync()
    {
        var sesion = await HttpContext.AuthenticateAsync(FrontSeguridadExtensions.EsquemaFront);
        if (sesion.Succeeded && sesion.Principal is not null)
        {
            UsuarioConSesion = $"{SesionFront.Nombre(sesion.Principal)} ({SesionFront.Rol(sesion.Principal)})";
        }
    }

    public async Task<IActionResult> OnPostTokenAsync()
    {
        var resultado = await _validador.ValidarAsync(Token);
        if (!resultado.Exito)
        {
            ModelState.AddModelError(string.Empty, resultado.MensajeError!);
            Token = null;
            return Page();
        }

        await IniciarSesionAsync(resultado.Principal!, resultado.Expira);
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
        await HttpContext.SignOutAsync(FrontSeguridadExtensions.EsquemaFront);
        return RedirectToPage("/Login");
    }

    private Task IniciarSesionAsync(ClaimsPrincipal principal, DateTimeOffset? expira) =>
        HttpContext.SignInAsync(
            FrontSeguridadExtensions.EsquemaFront,
            principal,
            new AuthenticationProperties
            {
                IsPersistent = false,
                ExpiresUtc = expira ?? DateTimeOffset.UtcNow.AddHours(1),
                AllowRefresh = false
            });

    // Evita redirecciones abiertas: solo se regresa a direcciones locales.
    private IActionResult RedirigirSeguro() =>
        !string.IsNullOrEmpty(ReturnUrl) && Url.IsLocalUrl(ReturnUrl)
            ? LocalRedirect(ReturnUrl)
            : RedirectToPage("/Index");
}
