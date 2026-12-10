using MediatR;
using Urgencias.Application.Comun;
using Urgencias.Application.Comun.Seguridad;
using Urgencias.Application.ModulosExternos;
using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Application.Repositorios;
using Urgencias.Domain.Comun;
using Urgencias.Domain.Entidades;

namespace Urgencias.Application.CasosUso.Sangre.SolicitarSangreEstabilizacion;

public sealed class SolicitarSangreEstabilizacionHandler
    : IRequestHandler<SolicitarSangreEstabilizacionCommand, Resultado<SolicitudSangreResponse>>
{
    private readonly IIngresoUrgenciasRepositorio _ingresoRepositorio;
    private readonly IRegistroClinicoRepositorio _registroClinicoRepositorio;
    private readonly IBancoDeSangreCliente _bancoDeSangre;
    private readonly IUsuarioActual _usuarioActual;

    public SolicitarSangreEstabilizacionHandler(
        IIngresoUrgenciasRepositorio ingresoRepositorio,
        IRegistroClinicoRepositorio registroClinicoRepositorio,
        IBancoDeSangreCliente bancoDeSangre,
        IUsuarioActual usuarioActual)
    {
        _ingresoRepositorio = ingresoRepositorio;
        _registroClinicoRepositorio = registroClinicoRepositorio;
        _bancoDeSangre = bancoDeSangre;
        _usuarioActual = usuarioActual;
    }

    public async Task<Resultado<SolicitudSangreResponse>> Handle(
        SolicitarSangreEstabilizacionCommand request,
        CancellationToken cancellationToken)
    {
        var folio = request.Folio.Trim();

        // Validación dentro de un comando: se lee del Primario.
        var ingreso = await _ingresoRepositorio.ObtenerPorFolioAsync(folio, cancellationToken);

        if (ingreso is null)
        {
            return Resultado<SolicitudSangreResponse>.Fallo(
                "FOLIO_NO_ENCONTRADO",
                $"No se encontró un ingreso con el folio '{folio}'.");
        }

        if (!ingreso.EstaActivo)
        {
            return Resultado<SolicitudSangreResponse>.Fallo(
                "INGRESO_NO_ACTIVO",
                "No es posible solicitar sangre para un folio que ya fue egresado.");
        }

        // Banco exige uidTriage a Urgencias: lo genera CU08 en cada clasificación.
        if (ingreso.UidTriageActual is not { } uidTriage || uidTriage == Guid.Empty)
        {
            return Resultado<SolicitudSangreResponse>.Fallo(
                "TRIAGE_PENDIENTE",
                "Banco de Sangre pide el triage del paciente: primero clasifícalo (CU08).");
        }

        var uidPaciente = ingreso.PacienteUuid != Guid.Empty
            ? ingreso.PacienteUuid
            : ingreso.PacienteUuidProvisional ?? Guid.Empty;

        if (uidPaciente == Guid.Empty)
        {
            return Resultado<SolicitudSangreResponse>.Fallo(
                "PACIENTE_SIN_UUID",
                "El ingreso no tiene UUID de paciente (ni provisional) para mandarlo a Banco de Sangre.");
        }

        var abierta = ingreso.SolicitudesSangre.Find(s =>
            s.Componente == request.Componente && !CodigosBancoSangre.EsEstadoCerrado(s.EstadoBanco));

        SolicitudSangreEstabilizacion solicitud;

        if (abierta is null)
        {
            solicitud = new SolicitudSangreEstabilizacion
            {
                Componente = request.Componente,
                Prioridad = request.Prioridad,
                UidTriage = uidTriage,
                Solicitadas = request.Cantidad,
                EstadoBanco = CodigosBancoSangre.EstadoPendienteEnvio,
                SolicitadoPor = _usuarioActual.UsuarioId,
                PersonalUuid = _usuarioActual.PersonalUuid,
                FechaSolicitudUtc = DateTimeOffset.UtcNow
            };

            // Se guarda ANTES de enviar: si Banco no responde, el UID queda para reintentar sin duplicar.
            var guardada = await _registroClinicoRepositorio.AgregarSolicitudSangreAsync(ingreso.Id, solicitud, cancellationToken);

            if (!guardada)
            {
                return Resultado<SolicitudSangreResponse>.Fallo(
                    "INGRESO_NO_ACTIVO",
                    "El folio fue egresado mientras se registraba la solicitud de sangre.");
            }
        }
        else if (abierta.EstadoBanco == CodigosBancoSangre.EstadoPendienteEnvio)
        {
            // Reintento: mismo UID, así que deben ser los mismos datos (Banco responde 409 si cambian).
            if (abierta.Solicitadas != request.Cantidad || abierta.Prioridad != request.Prioridad)
            {
                return Resultado<SolicitudSangreResponse>.Fallo(
                    "SOLICITUD_SANGRE_PENDIENTE",
                    $"Hay una solicitud de {CodigosBancoSangre.DeComponente(abierta.Componente)} por {abierta.Solicitadas} " +
                    "unidades que Banco no ha confirmado. Reintenta con la misma cantidad y prioridad.");
            }

            solicitud = abierta;
        }
        else
        {
            return Resultado<SolicitudSangreResponse>.Fallo(
                "SOLICITUD_SANGRE_EXISTENTE",
                $"Ya hay una solicitud de {CodigosBancoSangre.DeComponente(abierta.Componente)} con folio " +
                $"{abierta.FolioBancoSangre}. Para más unidades usa adicionales.");
        }

        return await EnviarABancoAsync(ingreso.Id, folio, uidPaciente, solicitud, cancellationToken);
    }

    private async Task<Resultado<SolicitudSangreResponse>> EnviarABancoAsync(
        Guid ingresoId,
        string folio,
        Guid uidPaciente,
        SolicitudSangreEstabilizacion solicitud,
        CancellationToken cancellationToken)
    {
        var contrato = new SolicitudSangre(
            solicitud.Id,
            uidPaciente,
            solicitud.Componente,
            solicitud.Solicitadas,
            solicitud.Prioridad,
            solicitud.UidTriage);

        try
        {
            var acuse = await _bancoDeSangre.CrearSolicitudAsync(contrato, cancellationToken);

            await _registroClinicoRepositorio.ConfirmarEnvioSolicitudSangreAsync(
                ingresoId, solicitud.Id, acuse.Folio, acuse.Estado, cancellationToken);

            solicitud.FolioBancoSangre = acuse.Folio;
            solicitud.EstadoBanco = acuse.Estado;

            return Resultado<SolicitudSangreResponse>.Ok(SolicitudSangreResponse.Desde(folio, solicitud, pendienteEnvio: false, []));
        }
        catch (HttpRequestException ex) when (FallosModuloExterno.EsRechazoDeDatos(ex))
        {
            // Se marca rechazada para que no bloquee una nueva solicitud del mismo componente.
            await _registroClinicoRepositorio.ActualizarEstadoSolicitudSangreAsync(
                ingresoId, solicitud.Id, CodigosBancoSangre.EstadoRechazada, 0, DateTimeOffset.UtcNow, cancellationToken);

            return Resultado<SolicitudSangreResponse>.Fallo(
                "BANCO_RECHAZO_SOLICITUD",
                $"Banco de Sangre rechazó la solicitud: {ex.Message}");
        }
        catch (Exception ex) when (FallosModuloExterno.EsFalloTransitorio(ex, cancellationToken))
        {
            // CONTRATO-HOSPITAL: si no responde en 5 s, el pedido queda PENDIENTE y el caso de uso sigue.
            return Resultado<SolicitudSangreResponse>.Ok(SolicitudSangreResponse.Desde(
                folio,
                solicitud,
                pendienteEnvio: true,
                ["Banco de Sangre no respondió. La solicitud quedó guardada; reintenta con los mismos datos y no se duplicará."]));
        }
    }
}
