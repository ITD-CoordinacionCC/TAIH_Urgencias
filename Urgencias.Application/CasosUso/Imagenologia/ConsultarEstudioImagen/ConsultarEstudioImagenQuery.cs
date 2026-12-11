using Urgencias.Application.Comun;
using Urgencias.Application.Comun.Seguridad;
using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Domain.Constantes;

namespace Urgencias.Application.CasosUso.Imagenologia.ConsultarEstudioImagen;

/// <summary>
/// CU22: consulta en Imagenología el estado, la realización y el informe de un estudio por su folio (IMG-...).
/// Quien pide, pregunta: Imagenología no avisa por callback.
/// </summary>
[AutorizarRoles(RolesUrgencias.Medico, RolesUrgencias.Enfermeria)]
public sealed record ConsultarEstudioImagenQuery(string FolioSolicitud)
    : IQuery<Resultado<EstadoEstudioImagenDto>>;
