using System.Net;
using MediatR;
using Urgencias.Application.Comun;
using Urgencias.Application.Comun.Seguridad;
using Urgencias.Application.ModulosExternos;
using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Application.Repositorios;
using Urgencias.Domain.Entidades;
using Urgencias.Domain.Enums;

namespace Urgencias.Application.CasosUso.Traslado.EnviarSolicitudPiso;

public sealed class EnviarSolicitudPisoHandler
    : IRequestHandler<EnviarSolicitudPisoCommand, Resultado<EnviarSolicitudPisoResponse>>
{
    public const string EstadoPendienteEnvio = "PENDIENTE_ENVIO";

    private readonly IIngresoUrgenciasRepositorio _ingresoRepositorio;
    private readonly IPisoHospitalarioCliente _pisoCliente;
    private readonly IUsuarioActual _usuarioActual;

    public EnviarSolicitudPisoHandler(
        IIngresoUrgenciasRepositorio ingresoRepositorio,
        IPisoHospitalarioCliente pisoCliente,
        IUsuarioActual usuarioActual)
    {
        _ingresoRepositorio = ingresoRepositorio;
        _pisoCliente = pisoCliente;
        _usuarioActual = usuarioActual;
    }

    public async Task<Resultado<EnviarSolicitudPisoResponse>> Handle(
        EnviarSolicitudPisoCommand request,
        CancellationToken cancellationToken)
    {
        var folio = request.Folio.Trim();
        var ingreso = await _ingresoRepositorio.ObtenerPorFolioAsync(folio, cancellationToken);

        if (ingreso is null)
        {
            return Resultado<EnviarSolicitudPisoResponse>.Fallo(
                "FOLIO_NO_ENCONTRADO",
                $"No se encontró un ingreso con el folio '{folio}'.");
        }

        if (!ingreso.EstaActivo)
        {
            return Resultado<EnviarSolicitudPisoResponse>.Fallo(
                "INGRESO_NO_ACTIVO",
                "No es posible enviar a piso un ingreso ya egresado.");
        }

        if (ingreso.TrasladoSolicitado is { } trasladoPrevio)
        {
            var referencia = trasladoPrevio.FolioSolicitudExterna is { } folioPrevio
                ? $" ({folioPrevio})"
                : " (pendiente de envío)";
            var mensaje = trasladoPrevio.Destino == DepartamentoExterno.PisoHospitalario
                ? $"Este ingreso ya tiene una solicitud a Piso Hospitalario{referencia}. No se puede enviar dos veces a piso."
                : $"Este ingreso ya fue enviado a Quirófano{referencia}. No se puede enviar a piso.";

            return Resultado<EnviarSolicitudPisoResponse>.Fallo("TRASLADO_YA_SOLICITADO", mensaje);
        }

        if (_usuarioActual.PersonalUuid is not { } medicoUuid || medicoUuid == Guid.Empty)
        {
            return Resultado<EnviarSolicitudPisoResponse>.Fallo(
                "MEDICO_SIN_IDENTIFICADOR",
                "El token del médico no trae personalUuid; Piso necesita saber quién envía al paciente.");
        }

        var diagnosticos = ConvertirDiagnosticos(ingreso.Diagnosticos);
        if (diagnosticos.Count == 0)
        {
            return Resultado<EnviarSolicitudPisoResponse>.Fallo(
                "SIN_DIAGNOSTICO",
                "Registra al menos un diagnóstico (CU13) antes de enviar al paciente a piso.");
        }

        var solicitud = new SolicitudIngresoPiso(
            ClaveOrigen: Guid.NewGuid(),
            FolioReferencia: ingreso.Folio,
            PacienteUuid: ingreso.PacienteUuid,
            MedicoSolicitanteUuid: medicoUuid,
            ServicioDestino: request.ServicioDestino,
            Diagnosticos: diagnosticos,
            EsUrgente: request.EsUrgente,
            Motivo: request.Motivo.Trim(),
            EdadPaciente: ingreso.EdadPacienteAnios,
            PacienteEmbarazada: ingreso.EstaEmbarazada,
            SangreEstabilizacion: SangreEstabilizacionMapeo.DesdeIngreso(ingreso.SolicitudesSangre));

        try
        {
            var acuse = await _pisoCliente.EnviarSolicitudIngresoAsync(solicitud, cancellationToken);

            ingreso.TrasladoSolicitado = new SolicitudTrasladoUrgencias
            {
                Destino = DepartamentoExterno.PisoHospitalario,
                ClaveOrigen = solicitud.ClaveOrigen,
                FolioSolicitudExterna = acuse.FolioSolicitud,
                Estado = acuse.Estado,
                Pendiente = false,
                SolicitadoPor = _usuarioActual.UsuarioId
            };
            await _ingresoRepositorio.ActualizarAsync(ingreso, cancellationToken);

            return Resultado<EnviarSolicitudPisoResponse>.Ok(new EnviarSolicitudPisoResponse(
                ingreso.Folio, solicitud.ClaveOrigen, acuse.FolioSolicitud, acuse.Estado, Pendiente: false));
        }
        catch (HttpRequestException ex) when (EsRechazoDeDatos(ex.StatusCode))
        {
            return Resultado<EnviarSolicitudPisoResponse>.Fallo(
                "PISO_RECHAZO_SOLICITUD",
                $"Piso Hospitalario rechazó la solicitud: {ex.Message}");
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested &&
                                   ex is HttpRequestException or TimeoutException or TaskCanceledException)
        {
            // CONTRATO-HOSPITAL: si no responde en 5 s, el pedido queda PENDIENTE y el caso de uso sigue.
            ingreso.TrasladoSolicitado = new SolicitudTrasladoUrgencias
            {
                Destino = DepartamentoExterno.PisoHospitalario,
                ClaveOrigen = solicitud.ClaveOrigen,
                FolioSolicitudExterna = null,
                Estado = EstadoPendienteEnvio,
                Pendiente = true,
                SolicitadoPor = _usuarioActual.UsuarioId
            };
            await _ingresoRepositorio.ActualizarAsync(ingreso, cancellationToken);

            return Resultado<EnviarSolicitudPisoResponse>.Ok(new EnviarSolicitudPisoResponse(
                ingreso.Folio, solicitud.ClaveOrigen, null, EstadoPendienteEnvio, Pendiente: true));
        }
    }

    /// <summary>
    /// Convierte los diagnósticos de CU13 al formato de Expediente/Piso, respetando lo que marcó el médico.
    /// - Si un código se registró varias veces, cuenta el registro más reciente.
    /// - PRINCIPAL: el más reciente marcado como Principal. Si ninguno lo está, el más reciente.
    ///   Solo se manda un PRINCIPAL; los demás van como SECUNDARIO.
    /// - La certeza (PRESUNTIVO o DEFINITIVO) se copia tal cual.
    /// </summary>
    public static IReadOnlyList<DiagnosticoContrato> ConvertirDiagnosticos(IEnumerable<RegistroDiagnostico> registros)
    {
        var vigentes = registros
            .Where(d => !string.IsNullOrWhiteSpace(d.CodigoCie10))
            .GroupBy(d => d.CodigoCie10.Trim().ToUpperInvariant())
            .Select(g => g.OrderByDescending(d => d.FechaRegistroUtc).First())
            .OrderByDescending(d => d.FechaRegistroUtc)
            .ToList();

        if (vigentes.Count == 0)
        {
            return [];
        }

        var principal = vigentes.FirstOrDefault(d => d.Tipo == TipoDiagnostico.Principal) ?? vigentes[0];

        return vigentes
            .OrderByDescending(d => ReferenceEquals(d, principal))
            .Select(d => new DiagnosticoContrato(
                d.CodigoCie10.Trim().ToUpperInvariant(),
                d.DescripcionCie10,
                ReferenceEquals(d, principal) ? "PRINCIPAL" : "SECUNDARIO",
                d.Certeza == CertezaDiagnostico.Definitivo ? "DEFINITIVO" : "PRESUNTIVO"))
            .ToList();
    }

    private static bool EsRechazoDeDatos(HttpStatusCode? status) =>
        status is >= HttpStatusCode.BadRequest and < HttpStatusCode.InternalServerError
        and not HttpStatusCode.Unauthorized
        and not HttpStatusCode.RequestTimeout
        and not HttpStatusCode.TooManyRequests;
}
