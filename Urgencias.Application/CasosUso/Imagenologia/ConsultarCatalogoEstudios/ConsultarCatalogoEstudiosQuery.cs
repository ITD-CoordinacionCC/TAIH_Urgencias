using Urgencias.Application.Comun;
using Urgencias.Application.Comun.Seguridad;
using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Domain.Constantes;

namespace Urgencias.Application.CasosUso.Imagenologia.ConsultarCatalogoEstudios;

/// <summary>Apoyo de CU22: catálogo activo de estudios de Imagenología (GET /api/catalogo/estudios).</summary>
[AutorizarRoles(RolesUrgencias.Medico)]
public sealed record ConsultarCatalogoEstudiosQuery()
    : IQuery<Resultado<IReadOnlyList<EstudioCatalogoDto>>>;
