using Urgencias.Application.ModulosExternos.Contratos;

namespace Urgencias.Application.ModulosExternos;

public interface IFarmaciaCliente : IModuloExterno<SolicitudMedicamento>
{
    /// <summary>Devuelve null si la clave no está en el Cuadro Básico.</summary>
    Task<MedicamentoCuadroBasico?> BuscarEnCuadroBasicoAsync(string clave, CancellationToken cancellationToken = default);
}
