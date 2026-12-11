using MediatR;
using Urgencias.Application.Comun;
using Urgencias.Application.Comun.Seguridad;
using Urgencias.Application.ModulosExternos;
using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Application.Repositorios;
using Urgencias.Domain.Comun;
using Urgencias.Domain.Enums;

namespace Urgencias.Application.CasosUso.Imagenologia.SolicitarEstudioImagen;

public sealed class SolicitarEstudioImagenHandler
    : IRequestHandler<SolicitarEstudioImagenCommand, Resultado<SolicitarEstudioImagenResponse>>
{
    private readonly IIngresoUrgenciasRepositorio _ingresoRepositorio;
    private readonly IImagenologiaCliente _imagenologia;
    private readonly IUsuarioActual _usuarioActual;

    public SolicitarEstudioImagenHandler(
        IIngresoUrgenciasRepositorio ingresoRepositorio,
        IImagenologiaCliente imagenologia,
        IUsuarioActual usuarioActual)
    {
        _ingresoRepositorio = ingresoRepositorio;
        _imagenologia = imagenologia;
        _usuarioActual = usuarioActual;
    }

    public async Task<Resultado<SolicitarEstudioImagenResponse>> Handle(
        SolicitarEstudioImagenCommand request,
        CancellationToken cancellationToken)
    {
        var folio = request.Folio.Trim();

        // Validación dentro de un comando: se lee del Primario.
        var ingreso = await _ingresoRepositorio.ObtenerPorFolioAsync(folio, cancellationToken);

        if (ingreso is null)
        {
            return Resultado<SolicitarEstudioImagenResponse>.Fallo(
                "FOLIO_NO_ENCONTRADO",
                $"No se encontró un ingreso con el folio '{folio}'.");
        }

        if (!ingreso.EstaActivo)
        {
            return Resultado<SolicitarEstudioImagenResponse>.Fallo(
                "INGRESO_NO_ACTIVO",
                "No es posible solicitar estudios para un folio que ya fue egresado.");
        }

        if (_usuarioActual.PersonalUuid is not { } medicoUuid || medicoUuid == Guid.Empty)
        {
            return Resultado<SolicitarEstudioImagenResponse>.Fallo(
                "MEDICO_SIN_IDENTIFICADOR",
                "El token del médico no trae personalUuid; Imagenología necesita saber quién solicita el estudio.");
        }

        var pacienteUuid = ingreso.PacienteUuid != Guid.Empty
            ? ingreso.PacienteUuid
            : ingreso.PacienteUuidProvisional ?? Guid.Empty;

        if (pacienteUuid == Guid.Empty)
        {
            return Resultado<SolicitarEstudioImagenResponse>.Fallo(
                "PACIENTE_SIN_UUID",
                "El ingreso no tiene UUID de paciente (ni provisional) para mandarlo a Imagenología.");
        }

        var prioridad = request.Prioridad ?? PrioridadDesdeTriage(ingreso.PrioridadActual);

        var solicitud = new SolicitudEstudioImagen(
            request.ClaveOrigen ?? Guid.NewGuid(),
            ingreso.Folio,
            pacienteUuid,
            request.Estudio,
            prioridad,
            medicoUuid,
            string.IsNullOrWhiteSpace(request.Indicaciones) ? null : request.Indicaciones.Trim());

        var codigoEstudio = CodigosImagenologia.DeEstudio(solicitud.Estudio);
        var codigoPrioridad = CodigosImagenologia.DePrioridad(solicitud.Prioridad);

        try
        {
            var acuse = await _imagenologia.CrearSolicitudAsync(solicitud, cancellationToken);

            return Resultado<SolicitarEstudioImagenResponse>.Ok(new SolicitarEstudioImagenResponse(
                ingreso.Folio, solicitud.ClaveOrigen, acuse.FolioSolicitud, codigoEstudio, codigoPrioridad, acuse.Estado, Pendiente: false));
        }
        catch (HttpRequestException ex) when (FallosModuloExterno.EsRechazoDeDatos(ex))
        {
            return Resultado<SolicitarEstudioImagenResponse>.Fallo(
                "IMAGENOLOGIA_RECHAZO_SOLICITUD",
                $"Imagenología rechazó la solicitud: {ex.Message}");
        }
        catch (Exception ex) when (FallosModuloExterno.EsFalloTransitorio(ex, cancellationToken))
        {
            // CONTRATO-HOSPITAL: si no responde en 5 s, el pedido queda PENDIENTE y el caso de uso sigue.
            return Resultado<SolicitarEstudioImagenResponse>.Ok(new SolicitarEstudioImagenResponse(
                ingreso.Folio, solicitud.ClaveOrigen, null, codigoEstudio, codigoPrioridad,
                CodigosImagenologia.EstadoPendienteEnvio, Pendiente: true));
        }
    }

    /// <summary>Prioridad del triage: Rojo o Naranja = URGENTE; Amarillo, Verde, Azul o sin triage = NORMAL.</summary>
    public static PrioridadEstudioImagen PrioridadDesdeTriage(PrioridadTriage? triage) =>
        triage is PrioridadTriage.Rojo or PrioridadTriage.Naranja
            ? PrioridadEstudioImagen.Urgente
            : PrioridadEstudioImagen.Normal;
}
