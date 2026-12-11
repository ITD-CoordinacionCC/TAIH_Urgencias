using Microsoft.AspNetCore.Authentication.Cookies;
using Urgencias.Domain.Constantes;

namespace Urgencias.Web.Seguridad;

/// <summary>
/// Seguridad del front Razor Pages (Persona C):
/// - Sesión con cookie HttpOnly + SameSite=Lax, creada a partir del JWT de Seguridad Informática.
/// - Antiforgery (CSRF) en todos los formularios POST (Razor Pages lo valida automáticamente).
/// - Rechazo por defecto: toda página exige un rol válido de Urgencias, salvo Login, Error y Privacy.
/// La API /api sigue usando solo JWT Bearer (sin cookie), así que no es vulnerable a CSRF.
/// </summary>
public static class FrontSeguridadExtensions
{
    public const string EsquemaFront = "UrgenciasFront";
    public const string PoliticaFront = "FrontUrgencias";
    public const string PoliticaFrontMedico = "FrontUrgenciasMedico";
    public const string PoliticaFrontRecepcion = "FrontUrgenciasRecepcion";
    public const string PoliticaFrontTriage = "FrontUrgenciasTriage";
    public const string PoliticaFrontEnfermeria = "FrontUrgenciasEnfermeria";

    public static IServiceCollection AgregarFrontUrgencias(this IServiceCollection services)
    {
        services.AddAuthentication()
            .AddCookie(EsquemaFront, options =>
            {
                options.Cookie.Name = "urg_sesion";
                options.Cookie.HttpOnly = true;
                // Lax (no Strict): al volver del SSO de Seguridad, Strict perdería la sesión en la redirección.
                // El CSRF sigue cubierto por los tokens antiforgery de cada formulario.
                options.Cookie.SameSite = SameSiteMode.Lax;
                options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
                options.LoginPath = "/Login";
                options.AccessDeniedPath = "/Login";
                options.ExpireTimeSpan = TimeSpan.FromMinutes(60);
                options.SlidingExpiration = false;
            });

        services.AddAuthorization(options =>
        {
            options.AddPolicy(PoliticaFront, policy =>
            {
                policy.AddAuthenticationSchemes(EsquemaFront);
                policy.RequireAssertion(ctx => PoliticasSeguridad.TieneAccesoPermitidoEnUrgencias(ctx.User));
            });

            options.AddPolicy(PoliticaFrontMedico, policy =>
            {
                policy.AddAuthenticationSchemes(EsquemaFront);
                policy.RequireAssertion(ctx => PoliticasSeguridad.TieneAlgunRolPermitido(ctx.User, RolesUrgencias.Medico));
            });

            options.AddPolicy(PoliticaFrontRecepcion, policy =>
            {
                policy.AddAuthenticationSchemes(EsquemaFront);
                policy.RequireAssertion(ctx => PoliticasSeguridad.TieneAlgunRolPermitido(ctx.User, RolesUrgencias.Recepcionista));
            });

            options.AddPolicy(PoliticaFrontEnfermeria, policy =>
            {
                policy.AddAuthenticationSchemes(EsquemaFront);
                policy.RequireAssertion(ctx => PoliticasSeguridad.TieneAlgunRolPermitido(ctx.User, RolesUrgencias.Enfermeria));
            });

            options.AddPolicy(PoliticaFrontTriage, policy =>
            {
                policy.AddAuthenticationSchemes(EsquemaFront);
                policy.RequireAssertion(ctx => PoliticasSeguridad.TieneAlgunRolPermitido(
                    ctx.User, RolesUrgencias.Enfermeria, RolesUrgencias.Medico));
            });
        });

        services.AddAntiforgery(options =>
        {
            options.Cookie.Name = "urg_csrf";
            options.Cookie.HttpOnly = true;
            options.Cookie.SameSite = SameSiteMode.Strict;
            options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        });

        services.AddRazorPages(options =>
        {
            options.Conventions.AuthorizeFolder("/", PoliticaFront);
            options.Conventions.AuthorizePage("/Quirofano/Solicitar", PoliticaFrontMedico);
            options.Conventions.AuthorizePage("/Piso/Solicitar", PoliticaFrontMedico);
            options.Conventions.AuthorizeFolder("/Recepcion", PoliticaFrontRecepcion);
            options.Conventions.AuthorizeFolder("/Triage", PoliticaFrontTriage);
            options.Conventions.AuthorizeFolder("/Valoracion", PoliticaFrontMedico);
            options.Conventions.AuthorizeFolder("/Atencion", PoliticaFrontTriage);
            options.Conventions.AuthorizePage("/Atencion/Administracion", PoliticaFrontEnfermeria);
            options.Conventions.AuthorizeFolder("/Egreso", PoliticaFrontTriage);
            options.Conventions.AuthorizePage("/Egreso/Egresar", PoliticaFrontMedico);
            options.Conventions.AllowAnonymousToPage("/Login");
            options.Conventions.AllowAnonymousToPage("/Error");
            options.Conventions.AllowAnonymousToPage("/Privacy");
        });

        services.AddScoped<ValidadorTokenFront>();
        services.AddScoped<Urgencias.Application.Comun.Seguridad.ITokenUsuarioActual, TokenUsuarioActualHttp>();

        return services;
    }
}
