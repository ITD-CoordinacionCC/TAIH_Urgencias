using Urgencias.Application.Comun;
using Urgencias.Application.Comun.Seguridad;
using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Domain.Constantes;

namespace Urgencias.Application.CasosUso.Insumos.ConsultarCatalogoInsumos;

/// <summary>Apoyo de CU21: lista fija de insumos de Almacén para elegir al pedir.</summary>
[AutorizarRoles(RolesUrgencias.Medico, RolesUrgencias.Enfermeria)]
public sealed record ConsultarCatalogoInsumosQuery()
    : IQuery<Resultado<IReadOnlyList<InsumoCatalogoDto>>>;
