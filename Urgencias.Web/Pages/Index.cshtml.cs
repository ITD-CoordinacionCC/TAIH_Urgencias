using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Urgencias.Web.Models;
using Urgencias.Web.Services;

namespace Urgencias.Web.Pages;

public class IndexModel : PageModel
{
    private readonly ITableroProvider _tablero;

    public IndexModel(ITableroProvider tablero) => _tablero = tablero;

    [BindProperty(SupportsGet = true)]
    public string? Estado { get; set; }

    public IReadOnlyList<PacienteEspera> Pacientes { get; private set; } = [];

    public async Task OnGetAsync()
    {
        // Solo se aceptan estados del catálogo; cualquier otro valor se ignora
        if (!string.IsNullOrEmpty(Estado) && !EstadosIngreso.Todos.Contains(Estado))
            Estado = null;

        Pacientes = await _tablero.ObtenerAsync(Estado);
    }
}