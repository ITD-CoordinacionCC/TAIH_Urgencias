using Urgencias.Web.Models;

namespace Urgencias.Web.Services;

public class TableroDeEjemplo : ITableroProvider
{
    public Task<IReadOnlyList<PacienteEspera>> ObtenerAsync(string? estado)
    {
        var ahora = DateTime.Now;

        var datos = new List<PacienteEspera>
        {
            new("URG-0001", Guid.NewGuid(), "Paciente de prueba 1", Prioridad.Rojo, "Dolor torácico intenso", "Reanimación", EstadosIngreso.EnAtencion, ahora.AddMinutes(-5)),
            new("URG-0002", Guid.NewGuid(), "Paciente de prueba 2", Prioridad.Naranja, "Dificultad respiratoria", "Consultorio 1", EstadosIngreso.EnAtencion, ahora.AddMinutes(-18)),
            new("URG-0003", Guid.NewGuid(), "Paciente de prueba 3", Prioridad.Amarillo, "Fractura de antebrazo", null, EstadosIngreso.EsperaAtencion, ahora.AddMinutes(-42)),
            new("URG-0004", Guid.NewGuid(), "Paciente de prueba 4", Prioridad.Amarillo, "Herida abierta en pierna", null, EstadosIngreso.EsperaAtencion, ahora.AddMinutes(-55)),
            new("URG-0005", Guid.NewGuid(), "Paciente de prueba 5", Prioridad.Verde, "Fiebre y malestar general", null, EstadosIngreso.EsperaAtencion, ahora.AddMinutes(-70)),
            new("URG-0006", Guid.NewGuid(), "Paciente de prueba 6", Prioridad.Verde, "Esguince de tobillo", null, EstadosIngreso.EsperaAtencion, ahora.AddMinutes(-25)),
            new("URG-0007", Guid.NewGuid(), "Paciente de prueba 7", Prioridad.Azul, "Control de receta", null, EstadosIngreso.EsperaTriage, ahora.AddMinutes(-10)),
            new("URG-0008", Guid.NewGuid(), "Paciente de prueba 8", Prioridad.Naranja, "Crisis convulsiva", "Consultorio 3", EstadosIngreso.EnAtencion, ahora.AddMinutes(-30)),
            new("URG-0009", Guid.NewGuid(), "No identificado", Prioridad.Naranja, "Accidente vehicular", null, EstadosIngreso.EsperaTriage, ahora.AddMinutes(-3)),
        };

        IEnumerable<PacienteEspera> lista = datos;
        if (!string.IsNullOrWhiteSpace(estado))
            lista = lista.Where(p => p.Estado == estado);

        // Primero la prioridad más grave y, a igual prioridad, quien lleva más tiempo esperando
        var ordenada = lista
            .OrderBy(p => p.Prioridad)
            .ThenByDescending(p => p.TiempoEspera)
            .ToList();

        return Task.FromResult<IReadOnlyList<PacienteEspera>>(ordenada);
    }
}