using Urgencias.Web.Models;

namespace Urgencias.Web.Services;

public interface ITableroProvider
{
    Task<IReadOnlyList<PacienteEspera>> ObtenerAsync(string? estado);
}