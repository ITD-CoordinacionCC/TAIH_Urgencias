using System.Security.Claims;
using Urgencias.Domain.Constantes;
using Urgencias.Web.Seguridad;

namespace Urgencias.Web.Front;

/// <summary>Datos del usuario de la sesión para mostrar en el menú.</summary>
public static class SesionFront
{
    public static bool EsMedico(ClaimsPrincipal user) =>
        PoliticasSeguridad.TieneAlgunRolPermitido(user, RolesUrgencias.Medico);

    public static bool EsEnfermeria(ClaimsPrincipal user) =>
        PoliticasSeguridad.TieneAlgunRolPermitido(user, RolesUrgencias.Enfermeria);

    public static bool EsRecepcion(ClaimsPrincipal user) =>
        PoliticasSeguridad.TieneAlgunRolPermitido(user, RolesUrgencias.Recepcionista);

    public static bool EsPersonalClinico(ClaimsPrincipal user) =>
        PoliticasSeguridad.TieneAlgunRolPermitido(user, RolesUrgencias.Medico, RolesUrgencias.Enfermeria);

    public static string Nombre(ClaimsPrincipal user) =>
        user.FindFirst("nombre")?.Value ?? user.FindFirst("sub")?.Value ?? "Usuario";

    public static string Rol(ClaimsPrincipal user) =>
        PoliticasSeguridad.ExtraerRoles(user).FirstOrDefault() switch
        {
            RolesUrgencias.Recepcionista => "Recepción",
            RolesUrgencias.Enfermeria => "Enfermería",
            RolesUrgencias.Medico => "Médico",
            var otro => otro ?? string.Empty
        };
}
