using MediatR;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Urgencias.Application.Comun;
using Urgencias.Application.Comun.Excepciones;

namespace Urgencias.Web.Front;

/// <summary>
/// Base de las páginas del front: ejecuta Commands/Queries de MediatR (pasan por Logging,
/// Autorización y Validación igual que la API) y convierte los errores en mensajes para la vista.
/// </summary>
public abstract class PaginaUrgenciasModel : PageModel
{
    protected async Task<Resultado<T>?> EjecutarAsync<T>(
        ISender sender,
        IRequest<Resultado<T>> solicitud,
        CancellationToken cancellationToken)
    {
        try
        {
            var resultado = await sender.Send(solicitud, cancellationToken);
            if (!resultado.Exito)
            {
                ModelState.AddModelError(string.Empty, resultado.MensajeError ?? "No se pudo completar la operación.");
            }

            return resultado;
        }
        catch (ValidacionNegocioException ex)
        {
            foreach (var (campo, mensajes) in ex.Errores)
            {
                foreach (var mensaje in mensajes)
                {
                    ModelState.AddModelError(campo, mensaje);
                }
            }

            return null;
        }
        catch (AccesoDenegadoException)
        {
            ModelState.AddModelError(string.Empty, "Tu rol no tiene permiso para esta operación.");
            return null;
        }
        catch (NoAutenticadoException)
        {
            ModelState.AddModelError(string.Empty, "Tu sesión expiró. Vuelve a iniciar sesión.");
            return null;
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested && EsFalloDeInfraestructura(ex))
        {
            ModelState.AddModelError(string.Empty, "La base de datos o un módulo externo no está disponible. Intenta de nuevo en unos segundos.");
            return null;
        }
    }

    private static bool EsFalloDeInfraestructura(Exception ex) =>
        ex is TimeoutException or HttpRequestException ||
        (ex.GetType().Namespace?.StartsWith("MongoDB", StringComparison.Ordinal) ?? false);
}
