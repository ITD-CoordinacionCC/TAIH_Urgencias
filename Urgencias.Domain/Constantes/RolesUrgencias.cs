namespace Urgencias.Domain.Constantes;

/// <summary>
/// Roles oficiales del contrato general del hospital (CONTRATO-HOSPITAL.md).
/// El token JWT común de Seguridad Informática envía estos valores en el claim "rol".
/// Urgencias no tiene rol Administrador: cualquier otro rol debe rechazarse con 403.
/// </summary>
public static class RolesUrgencias
{
    public const string Recepcionista = "URG_RECEPCIONISTA";
    public const string Enfermeria = "URG_ENFERMERIA";
    public const string Medico = "URG_MEDICO";

    /// <summary>Rol de servicio usado para comunicación máquina a máquina entre módulos del hospital.</summary>
    public const string Servicio = "SERVICIO";

    /// <summary>Alias mantenido por claridad semántica para procesos internos/servicios.</summary>
    public const string Sistema = Servicio;

    public const string CodigoModuloUrgencias = "URG";
    public const string CodigoModuloConsultaExterna = "CE";

    public static readonly IReadOnlySet<string> Todos = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        Recepcionista,
        Enfermeria,
        Medico,
        Servicio
    };

    public static bool EsRolValido(string? rol) =>
        !string.IsNullOrWhiteSpace(rol) && Todos.Contains(rol);
}
