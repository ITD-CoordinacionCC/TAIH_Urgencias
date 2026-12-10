using MediatR;
using Urgencias.Application.Comun;
using Urgencias.Application.Comun.Seguridad;
using Urgencias.Application.ModulosExternos;
using Urgencias.Application.Repositorios;
using Urgencias.Domain.Entidades;
using Urgencias.Domain.Enums;

namespace Urgencias.Application.CasosUso.Triage.ClasificarPrioridad;

public sealed class ClasificarPrioridadHandler
    : IRequestHandler<ClasificarPrioridadCommand, Resultado<ClasificarPrioridadResponse>>
{
    private readonly IIngresoUrgenciasRepositorio _ingresoRepositorio;
    private readonly ITrabajoSocialCliente _trabajoSocialCliente;
    private readonly IUsuarioActual _usuarioActual;

    public ClasificarPrioridadHandler(
        IIngresoUrgenciasRepositorio ingresoRepositorio,
        ITrabajoSocialCliente trabajoSocialCliente,
        IUsuarioActual usuarioActual)
    {
        _ingresoRepositorio = ingresoRepositorio;
        _trabajoSocialCliente = trabajoSocialCliente;
        _usuarioActual = usuarioActual;
    }

    public async Task<Resultado<ClasificarPrioridadResponse>> Handle(
        ClasificarPrioridadCommand request,
        CancellationToken cancellationToken)
    {
        var folio = request.Folio.Trim();
        var ingreso = await _ingresoRepositorio.ObtenerPorFolioAsync(folio, cancellationToken);

        if (ingreso is null)
        {
            return Resultado<ClasificarPrioridadResponse>.Fallo(
                "FOLIO_NO_ENCONTRADO",
                $"No se encontró un ingreso con el folio '{folio}'.");
        }

        if (!ingreso.EstaActivo)
        {
            return Resultado<ClasificarPrioridadResponse>.Fallo(
                "INGRESO_NO_ACTIVO",
                "No es posible clasificar o reclasificar un folio ya egresado.");
        }

        var prioridadAnterior = ingreso.PrioridadActual;
        var esRojo = request.Prioridad == PrioridadTriage.Rojo;
        var ahora = DateTimeOffset.UtcNow;

        // Cada clasificación o reclasificación genera su propio Guid UidTriage (requerido por Banco de Sangre).
        var clasificacion = new RegistroClasificacionTriage
        {
            UidTriage = Guid.NewGuid(),
            Prioridad = request.Prioridad,
            PrioridadAnterior = prioridadAnterior,
            ActivoAlertaRoja = esRojo,
            Justificacion = request.Justificacion.Trim(),
            ClasificadoPor = _usuarioActual.UsuarioId,
            FechaClasificacionUtc = ahora
        };

        ingreso.HistorialTriage.Add(clasificacion);
        ingreso.PrioridadActual = request.Prioridad;
        ingreso.UidTriageActual = clasificacion.UidTriage;
        ingreso.AlertaRojaActiva = esRojo;

        if (ingreso.Estado == EstadoIngresoUrgencias.EnEsperaDeTriage)
        {
            ingreso.Estado = EstadoIngresoUrgencias.EnEsperaDeAtencion;
        }

        // Regla confirmada: si es Rojo -> alerta roja y pasa automáticamente a Reanimación.
        if (esRojo)
        {
            var consultorios = await _trabajoSocialCliente.ObtenerConsultoriosDisponiblesAsync(cancellationToken);
            var salaReanimacion = consultorios.FirstOrDefault(c =>
                c.Area.Contains("Choque", StringComparison.OrdinalIgnoreCase) ||
                c.Nombre.Contains("Reanimaci", StringComparison.OrdinalIgnoreCase));

            if (salaReanimacion is not null)
            {
                ingreso.ConsultorioAsignadoId = salaReanimacion.ConsultorioId;
                ingreso.ConsultorioAsignadoNombre = salaReanimacion.Nombre;
                ingreso.MedicoAsignadoId = salaReanimacion.MedicoId;
                ingreso.MedicoAsignadoNombre = salaReanimacion.NombreMedico;
            }
            else
            {
                // Respaldo operativo: una emergencia roja nunca se bloquea si no hay sala en el catálogo.
                ingreso.ConsultorioAsignadoId = "REANIMACION";
                ingreso.ConsultorioAsignadoNombre = "Sala de Reanimación";
            }
        }

        await _ingresoRepositorio.ActualizarAsync(ingreso, cancellationToken);

        var respuesta = new ClasificarPrioridadResponse(
            ingreso.Folio,
            clasificacion.UidTriage,
            clasificacion.Prioridad,
            clasificacion.PrioridadAnterior,
            clasificacion.EsReclasificacion,
            ingreso.AlertaRojaActiva,
            ingreso.Estado,
            ingreso.ConsultorioAsignadoId,
            ingreso.ConsultorioAsignadoNombre,
            ingreso.MedicoAsignadoNombre,
            ingreso.HistorialTriage.Count,
            clasificacion.FechaClasificacionUtc);

        return Resultado<ClasificarPrioridadResponse>.Ok(respuesta);
    }
}
