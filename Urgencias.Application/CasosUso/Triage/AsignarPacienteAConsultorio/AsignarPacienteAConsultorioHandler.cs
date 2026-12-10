using MediatR;
using Urgencias.Application.Comun;
using Urgencias.Application.ModulosExternos;
using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Application.Repositorios;
using Urgencias.Domain.Enums;

namespace Urgencias.Application.CasosUso.Triage.AsignarPacienteAConsultorio;

public sealed class AsignarPacienteAConsultorioHandler
    : IRequestHandler<AsignarPacienteAConsultorioCommand, Resultado<AsignarPacienteAConsultorioResponse>>
{
    private readonly IIngresoUrgenciasRepositorio _ingresoRepositorio;
    private readonly ITrabajoSocialCliente _trabajoSocialCliente;

    public AsignarPacienteAConsultorioHandler(
        IIngresoUrgenciasRepositorio ingresoRepositorio,
        ITrabajoSocialCliente trabajoSocialCliente)
    {
        _ingresoRepositorio = ingresoRepositorio;
        _trabajoSocialCliente = trabajoSocialCliente;
    }

    public async Task<Resultado<AsignarPacienteAConsultorioResponse>> Handle(
        AsignarPacienteAConsultorioCommand request,
        CancellationToken cancellationToken)
    {
        var folio = request.Folio.Trim();
        var ingreso = await _ingresoRepositorio.ObtenerPorFolioAsync(folio, cancellationToken);

        if (ingreso is null)
        {
            return Resultado<AsignarPacienteAConsultorioResponse>.Fallo(
                "FOLIO_NO_ENCONTRADO",
                $"No se encontró un ingreso con el folio '{folio}'.");
        }

        if (!ingreso.EstaActivo)
        {
            return Resultado<AsignarPacienteAConsultorioResponse>.Fallo(
                "INGRESO_NO_ACTIVO",
                "No es posible asignar consultorio a un ingreso ya egresado.");
        }

        if (!ingreso.PrioridadActual.HasValue)
        {
            return Resultado<AsignarPacienteAConsultorioResponse>.Fallo(
                "SIN_CLASIFICACION_TRIAGE",
                "El paciente debe contar con clasificación de prioridad (CU08) antes de asignarse a un consultorio.");
        }

        var consultorios = await _trabajoSocialCliente.ObtenerConsultoriosDisponiblesAsync(cancellationToken);
        if (consultorios.Count == 0)
        {
            return Resultado<AsignarPacienteAConsultorioResponse>.Fallo(
                "SIN_CONSULTORIOS_DISPONIBLES",
                "Trabajo Social no reporta consultorios disponibles en este momento.");
        }

        var ocupacionPorConsultorio = await _ingresoRepositorio.ContarActivosPorConsultorioAsync(cancellationToken);
        var prioridad = ingreso.PrioridadActual.Value;

        var seleccion = !string.IsNullOrWhiteSpace(request.ConsultorioIdPreferido)
            ? SeleccionarConsultorioExplicito(request.ConsultorioIdPreferido.Trim(), consultorios, ocupacionPorConsultorio, ingreso.ConsultorioAsignadoId, prioridad)
            : SeleccionarConsultorioAutomatico(consultorios, ocupacionPorConsultorio, ingreso.ConsultorioAsignadoId, prioridad);

        if (!seleccion.Exito || seleccion.Consultorio is null)
        {
            return Resultado<AsignarPacienteAConsultorioResponse>.Fallo(
                seleccion.CodigoError!,
                seleccion.MensajeError!);
        }

        var elegido = seleccion.Consultorio;
        var ocupadosTrasAsignar = CalcularOcupacionTrasAsignar(
            elegido.ConsultorioId,
            ingreso.ConsultorioAsignadoId,
            ocupacionPorConsultorio);

        ingreso.ConsultorioAsignadoId = elegido.ConsultorioId;
        ingreso.ConsultorioAsignadoNombre = elegido.Nombre;
        ingreso.MedicoAsignadoId = elegido.MedicoId;
        ingreso.MedicoAsignadoNombre = elegido.NombreMedico;

        if (ingreso.Estado == EstadoIngresoUrgencias.EnEsperaDeTriage)
        {
            ingreso.Estado = EstadoIngresoUrgencias.EnEsperaDeAtencion;
        }

        await _ingresoRepositorio.ActualizarAsync(ingreso, cancellationToken);

        var capacidad = Math.Max(1, elegido.CapacidadMaxima);
        var saturacion = Math.Round((double)ocupadosTrasAsignar / capacidad * 100.0, 2);

        var respuesta = new AsignarPacienteAConsultorioResponse(
            ingreso.Folio,
            prioridad,
            elegido.ConsultorioId,
            elegido.Nombre,
            elegido.Area,
            elegido.MedicoId,
            elegido.NombreMedico,
            ocupadosTrasAsignar,
            capacidad,
            saturacion);

        return Resultado<AsignarPacienteAConsultorioResponse>.Ok(respuesta);
    }

    private static (bool Exito, ConsultorioDisponibleDto? Consultorio, string? CodigoError, string? MensajeError)
        SeleccionarConsultorioExplicito(
            string consultorioId,
            IReadOnlyList<ConsultorioDisponibleDto> consultorios,
            IReadOnlyDictionary<string, int> ocupacion,
            string? consultorioActualDelPaciente,
            PrioridadTriage prioridad)
    {
        var encontrado = consultorios.FirstOrDefault(c =>
            string.Equals(c.ConsultorioId, consultorioId, StringComparison.OrdinalIgnoreCase));

        if (encontrado is null)
        {
            return (false, null, "CONSULTORIO_NO_DISPONIBLE",
                $"El consultorio '{consultorioId}' no existe o no está disponible.");
        }

        var ocupados = ObtenerOcupadosSinContarAlMismoPaciente(encontrado.ConsultorioId, consultorioActualDelPaciente, ocupacion);
        var capacidad = Math.Max(1, encontrado.CapacidadMaxima);

        if (ocupados >= capacidad && prioridad != PrioridadTriage.Rojo)
        {
            return (false, null, "CONSULTORIO_SATURADO",
                $"El consultorio '{encontrado.Nombre}' se encuentra al 100 % de su capacidad ({ocupados}/{capacidad}).");
        }

        return (true, encontrado, null, null);
    }

    private static (bool Exito, ConsultorioDisponibleDto? Consultorio, string? CodigoError, string? MensajeError)
        SeleccionarConsultorioAutomatico(
            IReadOnlyList<ConsultorioDisponibleDto> consultorios,
            IReadOnlyDictionary<string, int> ocupacion,
            string? consultorioActualDelPaciente,
            PrioridadTriage prioridad)
    {
        if (prioridad == PrioridadTriage.Rojo)
        {
            // Prioridad Rojo: priorizar sala de Choque/Reanimación (incluso si está llena, no se rechaza emergencia vital).
            var salasReanimacion = consultorios.Where(EsSalaReanimacion).ToList();
            if (salasReanimacion.Count > 0)
            {
                var mejorReanimacion = OrdenarPorMenorSaturacion(salasReanimacion, ocupacion, consultorioActualDelPaciente).First();
                return (true, mejorReanimacion, null, null);
            }

            var mejorCualquiera = OrdenarPorMenorSaturacion(consultorios, ocupacion, consultorioActualDelPaciente).First();
            return (true, mejorCualquiera, null, null);
        }

        // Prioridades Naranja a Azul: reservar Reanimación para Rojos y elegir el consultorio general con menor saturación y cupo libre.
        var generales = consultorios.Where(c => !EsSalaReanimacion(c)).ToList();
        var candidatos = generales.Count > 0 ? generales : consultorios;

        var conCupo = candidatos
            .Where(c => ObtenerOcupadosSinContarAlMismoPaciente(c.ConsultorioId, consultorioActualDelPaciente, ocupacion)
                        < Math.Max(1, c.CapacidadMaxima))
            .ToList();

        if (conCupo.Count == 0)
        {
            return (false, null, "TODOS_LOS_CONSULTORIOS_SATURADOS",
                "Todos los consultorios disponibles se encuentran saturados en este momento.");
        }

        var elegido = OrdenarPorMenorSaturacion(conCupo, ocupacion, consultorioActualDelPaciente).First();
        return (true, elegido, null, null);
    }

    private static IOrderedEnumerable<ConsultorioDisponibleDto> OrdenarPorMenorSaturacion(
        IEnumerable<ConsultorioDisponibleDto> lista,
        IReadOnlyDictionary<string, int> ocupacion,
        string? consultorioActualDelPaciente) =>
        lista
            .OrderBy(c =>
            {
                var ocupados = ObtenerOcupadosSinContarAlMismoPaciente(c.ConsultorioId, consultorioActualDelPaciente, ocupacion);
                return (double)ocupados / Math.Max(1, c.CapacidadMaxima);
            })
            .ThenBy(c => ObtenerOcupadosSinContarAlMismoPaciente(c.ConsultorioId, consultorioActualDelPaciente, ocupacion))
            .ThenBy(c => c.ConsultorioId, StringComparer.OrdinalIgnoreCase);

    private static int ObtenerOcupadosSinContarAlMismoPaciente(
        string consultorioId,
        string? consultorioActualDelPaciente,
        IReadOnlyDictionary<string, int> ocupacion)
    {
        var actuales = ocupacion.TryGetValue(consultorioId, out var count) ? count : 0;
        if (string.Equals(consultorioId, consultorioActualDelPaciente, StringComparison.OrdinalIgnoreCase) && actuales > 0)
        {
            return actuales - 1;
        }

        return actuales;
    }

    private static int CalcularOcupacionTrasAsignar(
        string consultorioId,
        string? consultorioActualDelPaciente,
        IReadOnlyDictionary<string, int> ocupacion) =>
        ObtenerOcupadosSinContarAlMismoPaciente(consultorioId, consultorioActualDelPaciente, ocupacion) + 1;

    private static bool EsSalaReanimacion(ConsultorioDisponibleDto c) =>
        c.Area.Contains("Choque", StringComparison.OrdinalIgnoreCase) ||
        c.Nombre.Contains("Reanimaci", StringComparison.OrdinalIgnoreCase);
}
