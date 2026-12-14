using MediatR;
using Urgencias.Application.Comun;
using Urgencias.Application.Comun.Seguridad;
using Urgencias.Application.ModulosExternos;
using Urgencias.Application.Repositorios;
using Urgencias.Domain.Entidades;
using Urgencias.Domain.Enums;

namespace Urgencias.Application.CasosUso.Egreso.EgresarPaciente;

public sealed class EgresarPacienteHandler
    : IRequestHandler<EgresarPacienteCommand, Resultado<EgresarPacienteResponse>>
{
    private readonly IIngresoUrgenciasRepositorio _ingresoRepositorio;
    private readonly IRegistroClinicoRepositorio _registroClinicoRepositorio;
    private readonly ICatalogoCie10Repositorio _catalogoCie10;
    private readonly IExpedienteReportesCliente _expediente;
    private readonly IUsuarioActual _usuarioActual;

    public EgresarPacienteHandler(
        IIngresoUrgenciasRepositorio ingresoRepositorio,
        IRegistroClinicoRepositorio registroClinicoRepositorio,
        ICatalogoCie10Repositorio catalogoCie10,
        IExpedienteReportesCliente expediente,
        IUsuarioActual usuarioActual)
    {
        _ingresoRepositorio = ingresoRepositorio;
        _registroClinicoRepositorio = registroClinicoRepositorio;
        _catalogoCie10 = catalogoCie10;
        _expediente = expediente;
        _usuarioActual = usuarioActual;
    }

    public async Task<Resultado<EgresarPacienteResponse>> Handle(
        EgresarPacienteCommand request,
        CancellationToken cancellationToken)
    {
        var folio = request.Folio.Trim();
        var ingreso = await _ingresoRepositorio.ObtenerPorFolioAsync(folio, cancellationToken);

        if (ingreso is null)
        {
            return Resultado<EgresarPacienteResponse>.Fallo(
                "FOLIO_NO_ENCONTRADO",
                $"No se encontró un ingreso con el folio '{folio}'.");
        }

        if (!ingreso.EstaActivo)
        {
            return Resultado<EgresarPacienteResponse>.Fallo(
                "INGRESO_NO_ACTIVO",
                "Este folio ya fue egresado.");
        }

        var requiereValoracion = request.Tipo is not (TipoEgreso.AltaVoluntaria or TipoEgreso.Defuncion);

        if (requiereValoracion && ingreso.Estado != EstadoIngresoUrgencias.EnAtencion)
        {
            return Resultado<EgresarPacienteResponse>.Fallo(
                "VALORACION_NO_INICIADA",
                "Para dar de alta, trasladar o referir, primero se debe iniciar la valoración médica (CU11).");
        }

        if (requiereValoracion && !ingreso.Diagnosticos.Exists(d => d.Tipo == TipoDiagnostico.Principal))
        {
            return Resultado<EgresarPacienteResponse>.Fallo(
                "DIAGNOSTICO_REQUERIDO",
                "Registra el diagnóstico principal (CU13) antes de egresar al paciente.");
        }

        var errorTraslado = ValidarTrasladoDestino(ingreso, request.Tipo, request.FolioDestino);
        if (errorTraslado is not null)
        {
            return errorTraslado;
        }

        DatosDefuncion? defuncion = null;
        if (request.Tipo == TipoEgreso.Defuncion)
        {
            var causa = await _catalogoCie10.ObtenerPorCodigoAsync(request.CausaDefuncionCie10!.Trim(), cancellationToken);
            if (causa is null)
            {
                return Resultado<EgresarPacienteResponse>.Fallo(
                    "CIE10_NO_ENCONTRADO",
                    $"El código '{request.CausaDefuncionCie10.Trim()}' no existe en el catálogo CIE-10.");
            }

            defuncion = new DatosDefuncion
            {
                FechaHoraDefuncionUtc = request.FechaHoraDefuncion!.Value.ToUniversalTime(),
                CausaDirectaCie10 = causa.Codigo,
                CausaDirectaDescripcion = causa.Descripcion,
                Observaciones = Vacio(request.Observaciones)
            };
        }

        var egreso = new EgresoUrgencias
        {
            Tipo = request.Tipo,
            IndicacionesEgreso = Vacio(request.IndicacionesEgreso),
            UnidadDestino = request.Tipo == TipoEgreso.ReferenciaOtraUnidad ? Vacio(request.UnidadDestino) : null,
            FolioDestino = request.Tipo is TipoEgreso.TrasladoPiso or TipoEgreso.TrasladoQuirofano
                ? ingreso.TrasladoSolicitado?.FolioSolicitudExterna ?? Vacio(request.FolioDestino)
                : null,
            Defuncion = defuncion,
            RegistradoPor = _usuarioActual.UsuarioId,
            MedicoNombre = _usuarioActual.Nombre,
            PersonalUuid = _usuarioActual.PersonalUuid,
            FechaEgresoUtc = DateTimeOffset.UtcNow
        };

        var guardado = await _registroClinicoRepositorio.RegistrarEgresoAsync(ingreso.Id, egreso, cancellationToken);
        if (!guardado)
        {
            return Resultado<EgresarPacienteResponse>.Fallo(
                "INGRESO_NO_ACTIVO",
                "Otro usuario egresó este folio al mismo tiempo.");
        }

        ingreso.Estado = EstadoIngresoUrgencias.Egresado;
        ingreso.Egreso = egreso;

        // CU29: el reporte va después de guardar el egreso; si Expediente falla, el egreso no se pierde.
        var envio = await EnvioReporteAtencion.EnviarAsync(ingreso, _expediente, _registroClinicoRepositorio, cancellationToken);

        return Resultado<EgresarPacienteResponse>.Ok(new EgresarPacienteResponse(
            ingreso.Folio,
            egreso.Tipo,
            egreso.FechaEgresoUtc,
            envio.Estado,
            envio.FolioDocumento,
            envio.Motivo));
    }

    private static Resultado<EgresarPacienteResponse>? ValidarTrasladoDestino(
        IngresoUrgencias ingreso,
        TipoEgreso tipo,
        string? folioDestino)
    {
        if (tipo is not (TipoEgreso.TrasladoPiso or TipoEgreso.TrasladoQuirofano))
        {
            return null;
        }

        var destinoEsperado = tipo == TipoEgreso.TrasladoPiso
            ? DepartamentoExterno.PisoHospitalario
            : DepartamentoExterno.Quirofano;
        var nombreDestino = tipo == TipoEgreso.TrasladoPiso ? "Piso Hospitalario" : "Quirófano";

        if (ingreso.TrasladoSolicitado is not { } traslado)
        {
            return Resultado<EgresarPacienteResponse>.Fallo(
                "TRASLADO_NO_SOLICITADO",
                $"Primero debes solicitar el traslado a {nombreDestino} antes de egresar con ese destino.");
        }

        if (traslado.Destino != destinoEsperado)
        {
            var destinoReal = traslado.Destino == DepartamentoExterno.PisoHospitalario
                ? "Piso Hospitalario"
                : "Quirófano";
            var refFolio = traslado.FolioSolicitudExterna is { } f ? $" ({f})" : string.Empty;
            return Resultado<EgresarPacienteResponse>.Fallo(
                "DESTINO_TRASLADO_NO_COINCIDE",
                $"Este ingreso tiene registrado un traslado a {destinoReal}{refFolio}, no a {nombreDestino}.");
        }

        if (traslado.FolioSolicitudExterna is { } folioRegistrado &&
            !string.Equals(Vacio(folioDestino), folioRegistrado, StringComparison.OrdinalIgnoreCase))
        {
            return Resultado<EgresarPacienteResponse>.Fallo(
                "FOLIO_DESTINO_NO_COINCIDE",
                $"El folio destino debe coincidir con el folio de {nombreDestino} registrado para este ingreso ({folioRegistrado}).");
        }

        return null;
    }

    private static string? Vacio(string? texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();
}
