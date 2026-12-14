using System.Net;
using MediatR;
using Urgencias.Application.Comun;
using Urgencias.Application.Comun.Seguridad;
using Urgencias.Application.ModulosExternos;
using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Application.Repositorios;
using Urgencias.Domain.Entidades;
using Urgencias.Domain.Enums;

namespace Urgencias.Application.CasosUso.Traslado.EnviarSolicitudCirugia;

public sealed class EnviarSolicitudCirugiaHandler
    : IRequestHandler<EnviarSolicitudCirugiaCommand, Resultado<EnviarSolicitudCirugiaResponse>>
{
    public const string EstadoPendienteEnvio = "PENDIENTE_ENVIO";

    private readonly IIngresoUrgenciasRepositorio _ingresoRepositorio;
    private readonly IQuirofanoCliente _quirofanoCliente;
    private readonly IUsuarioActual _usuarioActual;

    public EnviarSolicitudCirugiaHandler(
        IIngresoUrgenciasRepositorio ingresoRepositorio,
        IQuirofanoCliente quirofanoCliente,
        IUsuarioActual usuarioActual)
    {
        _ingresoRepositorio = ingresoRepositorio;
        _quirofanoCliente = quirofanoCliente;
        _usuarioActual = usuarioActual;
    }

    public async Task<Resultado<EnviarSolicitudCirugiaResponse>> Handle(
        EnviarSolicitudCirugiaCommand request,
        CancellationToken cancellationToken)
    {
        var folio = request.Folio.Trim();
        var ingreso = await _ingresoRepositorio.ObtenerPorFolioAsync(folio, cancellationToken);

        if (ingreso is null)
        {
            return Resultado<EnviarSolicitudCirugiaResponse>.Fallo(
                "FOLIO_NO_ENCONTRADO",
                $"No se encontró un ingreso con el folio '{folio}'.");
        }

        if (!ingreso.EstaActivo)
        {
            return Resultado<EnviarSolicitudCirugiaResponse>.Fallo(
                "INGRESO_NO_ACTIVO",
                "No es posible solicitar cirugía para un ingreso ya egresado.");
        }

        if (ingreso.TrasladoSolicitado is { } trasladoPrevio)
        {
            var referencia = trasladoPrevio.FolioSolicitudExterna is { } folioPrevio
                ? $" ({folioPrevio})"
                : " (pendiente de envío)";
            var mensaje = trasladoPrevio.Destino == DepartamentoExterno.Quirofano
                ? $"Este ingreso ya tiene una solicitud a Quirófano{referencia}. No se puede enviar dos veces a quirófano."
                : $"Este ingreso ya fue enviado a Piso Hospitalario{referencia}. No se puede enviar a quirófano.";

            return Resultado<EnviarSolicitudCirugiaResponse>.Fallo("TRASLADO_YA_SOLICITADO", mensaje);
        }

        if (_usuarioActual.PersonalUuid is not { } medicoUuid || medicoUuid == Guid.Empty)
        {
            return Resultado<EnviarSolicitudCirugiaResponse>.Fallo(
                "MEDICO_SIN_IDENTIFICADOR",
                "El token del médico no trae personalUuid; Quirófano necesita saber quién solicita la cirugía.");
        }

        var solicitud = new SolicitudCirugia(
            ClaveOrigen: Guid.NewGuid(),
            FolioReferencia: ingreso.Folio,
            PacienteUuid: ingreso.PacienteUuid,
            MedicoSolicitanteUuid: medicoUuid,
            ClaveProcedimiento: request.ClaveProcedimiento.Trim(),
            Diagnostico: request.Diagnostico.Trim(),
            Cie10: request.Cie10.Trim().ToUpperInvariant(),
            TipoCirugia: request.TipoCirugia,
            EdadPaciente: ingreso.EdadPacienteAnios,
            PacienteEmbarazada: ingreso.EstaEmbarazada,
            RequiereSangre: request.RequiereSangre,
            ComponenteSangre: request.RequiereSangre ? request.ComponenteSangre : null,
            UnidadesSangre: request.RequiereSangre ? request.UnidadesSangre : null,
            SangreEstabilizacion: SangreEstabilizacionMapeo.DesdeIngreso(ingreso.SolicitudesSangre));

        try
        {
            var acuse = await _quirofanoCliente.EnviarSolicitudCirugiaAsync(solicitud, cancellationToken);

            ingreso.TrasladoSolicitado = new SolicitudTrasladoUrgencias
            {
                Destino = DepartamentoExterno.Quirofano,
                ClaveOrigen = solicitud.ClaveOrigen,
                FolioSolicitudExterna = acuse.FolioSolicitud,
                Estado = acuse.Estado,
                Pendiente = false,
                SolicitadoPor = _usuarioActual.UsuarioId
            };
            await _ingresoRepositorio.ActualizarAsync(ingreso, cancellationToken);

            return Resultado<EnviarSolicitudCirugiaResponse>.Ok(new EnviarSolicitudCirugiaResponse(
                ingreso.Folio,
                solicitud.ClaveOrigen,
                acuse.FolioSolicitud,
                acuse.Estado,
                Pendiente: false,
                acuse.Avisos));
        }
        catch (HttpRequestException ex) when (EsRechazoDeDatos(ex.StatusCode))
        {
            // Quirófano rechazó los datos (4xx): respondemos con nuestro propio error, sin copiar su JSON.
            return Resultado<EnviarSolicitudCirugiaResponse>.Fallo(
                "QUIROFANO_RECHAZO_SOLICITUD",
                $"Quirófano rechazó la solicitud: {ex.Message}");
        }
        catch (Exception ex) when (EsFalloTransitorio(ex, cancellationToken))
        {
            // CONTRATO-HOSPITAL: si no responde en 5 s, el pedido queda PENDIENTE y el caso de uso sigue.
            ingreso.TrasladoSolicitado = new SolicitudTrasladoUrgencias
            {
                Destino = DepartamentoExterno.Quirofano,
                ClaveOrigen = solicitud.ClaveOrigen,
                FolioSolicitudExterna = null,
                Estado = EstadoPendienteEnvio,
                Pendiente = true,
                SolicitadoPor = _usuarioActual.UsuarioId
            };
            await _ingresoRepositorio.ActualizarAsync(ingreso, cancellationToken);

            return Resultado<EnviarSolicitudCirugiaResponse>.Ok(new EnviarSolicitudCirugiaResponse(
                ingreso.Folio,
                solicitud.ClaveOrigen,
                FolioSolicitudQuirofano: null,
                EstadoPendienteEnvio,
                Pendiente: true,
                Avisos: ["Quirófano no respondió. La solicitud quedó guardada para reintentarse sin duplicarse."]));
        }
    }

    private static bool EsRechazoDeDatos(HttpStatusCode? status) =>
        status is >= HttpStatusCode.BadRequest and < HttpStatusCode.InternalServerError
        and not HttpStatusCode.Unauthorized
        and not HttpStatusCode.RequestTimeout
        and not HttpStatusCode.TooManyRequests;

    private static bool EsFalloTransitorio(Exception ex, CancellationToken cancellationToken) =>
        !cancellationToken.IsCancellationRequested &&
        ex is HttpRequestException or TimeoutException or TaskCanceledException;
}
