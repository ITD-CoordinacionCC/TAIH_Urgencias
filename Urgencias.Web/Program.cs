using Urgencias.Application;
using Urgencias.Application.Comun.Seguridad;
using Urgencias.Infrastructure;
using Urgencias.Web.Despliegue;
using Urgencias.Web.Middleware;
using Urgencias.Web.Seguridad;

var builder = WebApplication.CreateBuilder(args);

// Límite de tamaño de cuerpo a nivel Kestrel (también se refuerza en LimiteCuerpoApiMiddleware)
var maxBodyBytes = builder.Configuration.GetValue<long?>("SeguridadApi:MaxRequestBodyBytes") ?? 262_144;
builder.WebHost.ConfigureKestrel(options =>
{
    options.AddServerHeader = false;
    options.Limits.MaxRequestBodySize = Math.Max(1024, maxBodyBytes);
});

// Capas Clean Architecture / CQRS (MediatR 12, Behaviors, FluentValidation, MongoDB Replica Set y simulados)
builder.Services.AgregarApplication();
builder.Services.AgregarInfrastructure(builder.Configuration);

// Seguridad de la API: JWT de Seguridad Informática, políticas por rol (deny-by-default),
// rechazo de Administrador, rate limiting, timeouts y encabezados de proxy nginx.
builder.Services.AgregarSeguridadApi(builder.Configuration, builder.Environment);
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<IUsuarioActual, UsuarioActualHttp>();

// API REST (Controllers) + Caché de salida corta para el tablero (CU10) + Front Razor Pages (Persona C)
builder.Services.AddOutputCache(options =>
{
    options.AddPolicy(PoliticaCacheTablero.Nombre, new PoliticaCacheTablero());
});
builder.Services.AddControllers();
// Front Razor Pages (Persona C): sesión con cookie a partir del JWT, antiforgery y rechazo por defecto.
builder.Services.AgregarFrontUrgencias();
// Inicio de sesión único con Seguridad (OIDC + PKCE); solo se activa si el .env trae Seguridad__ClientId y su secreto.
builder.Services.AgregarSsoSeguridad(builder.Configuration);
// 3 réplicas detrás de nginx: llaves compartidas para cookies y CSRF (Persona C).
builder.Services.AgregarLlavesCompartidas(builder.Configuration);

var app = builder.Build();

app.UseForwardedHeaders();
app.UseMiddleware<CabecerasSeguridadMiddleware>();

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.UseMiddleware<LimiteCuerpoApiMiddleware>();
app.UseMiddleware<ManejadorExcepcionesApiMiddleware>();

// Regla CONTRATO-HOSPITAL.md: sin redirección a HTTPS (la API corre en HTTP puerto 5111).
app.UseRouting();
app.UseRequestTimeouts();

app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();
app.UseOutputCache();

// Rechazo por defecto + rate limiting automático en 100% de los controladores /api
app.MapControllers()
   .RequireAuthorization(PoliticasSeguridad.AccesoApiUrgencias)
   .RequireRateLimiting(PoliticasSeguridad.RateLimitApiGeneral);

// Salud de la réplica para nginx, Docker y la demo de carga (sin token, sin datos de pacientes).
app.MapearSalud();

app.MapStaticAssets();
app.MapRazorPages()
   .WithStaticAssets();

await app.RunAsync();

// Permite pruebas de integración con WebApplicationFactory<Program> en Urgencias.Tests.
public partial class Program
{
    protected Program() { }
}
