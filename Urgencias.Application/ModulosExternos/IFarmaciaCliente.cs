using Urgencias.Application.ModulosExternos.Contratos;

namespace Urgencias.Application.ModulosExternos;

/// <summary>
/// Cliente de Servicio de Farmacias (equipo 5) para CU19 y CU23.
/// [Suposición] Solo existe la versión simulada: Farmacia aún no publica su API.
/// </summary>
public interface IFarmaciaCliente : IModuloExterno
{
    /// <summary>Devuelve null si la clave no está en el Cuadro Básico.</summary>
    Task<MedicamentoCuadroBasico?> BuscarEnCuadroBasicoAsync(string clave, CancellationToken cancellationToken = default);

    /// <summary>Envía la receta. Reenviar la misma ClaveOrigen devuelve el mismo folio.</summary>
    Task<AcuseRecetaFarmacia> EnviarRecetaAsync(SolicitudMedicamento solicitud, CancellationToken cancellationToken = default);

    /// <summary>Devuelve null si Farmacia no conoce el folio.</summary>
    Task<AcuseRecetaFarmacia?> ConsultarRecetaAsync(string folioFarmacia, CancellationToken cancellationToken = default);
}
