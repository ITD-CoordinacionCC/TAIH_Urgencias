using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Domain.Enums;

namespace Urgencias.Application.ModulosExternos;

/// <summary>
/// Lo que tienen en común los 4 módulos: decir quiénes son y consultar el estado de una solicitud.
/// CU23 recibe todos los IModuloExterno y elige el que corresponde por Departamento.
/// </summary>
public interface IModuloExterno
{
    DepartamentoExterno Departamento { get; }

    /// <summary>Devuelve null si el módulo no conoce ese folio.</summary>
    Task<EstadoSolicitudExterna?> ConsultarEstadoAsync(string folioExterno, CancellationToken cancellationToken = default);
}
