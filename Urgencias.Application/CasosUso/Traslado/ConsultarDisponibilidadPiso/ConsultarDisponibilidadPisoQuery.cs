using Urgencias.Application.Comun;
using Urgencias.Application.Comun.Seguridad;
using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Domain.Constantes;

namespace Urgencias.Application.CasosUso.Traslado.ConsultarDisponibilidadPiso;

/// <summary>CU25 (apoyo): lugares disponibles en Piso por servicio, para decidir a dónde enviar.</summary>
[AutorizarRoles(RolesUrgencias.Medico, RolesUrgencias.Enfermeria)]
public sealed record ConsultarDisponibilidadPisoQuery()
    : IQuery<Resultado<IReadOnlyList<DisponibilidadPisoDto>>>;
