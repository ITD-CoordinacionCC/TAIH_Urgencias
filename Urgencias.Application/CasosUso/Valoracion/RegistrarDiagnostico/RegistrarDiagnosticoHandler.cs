using MediatR;
using Urgencias.Application.Comun;
using Urgencias.Application.Comun.Seguridad;
using Urgencias.Application.Repositorios;
using Urgencias.Domain.Entidades;
using Urgencias.Domain.Enums;

namespace Urgencias.Application.CasosUso.Valoracion.RegistrarDiagnostico;

public sealed class RegistrarDiagnosticoHandler
    : IRequestHandler<RegistrarDiagnosticoCommand, Resultado<RegistrarDiagnosticoResponse>>
{
    private readonly IIngresoUrgenciasRepositorio _ingresoRepositorio;
    private readonly IRegistroClinicoRepositorio _registroClinicoRepositorio;
    private readonly ICatalogoCie10Repositorio _catalogoCie10;
    private readonly IUsuarioActual _usuarioActual;

    public RegistrarDiagnosticoHandler(
        IIngresoUrgenciasRepositorio ingresoRepositorio,
        IRegistroClinicoRepositorio registroClinicoRepositorio,
        ICatalogoCie10Repositorio catalogoCie10,
        IUsuarioActual usuarioActual)
    {
        _ingresoRepositorio = ingresoRepositorio;
        _registroClinicoRepositorio = registroClinicoRepositorio;
        _catalogoCie10 = catalogoCie10;
        _usuarioActual = usuarioActual;
    }

    public async Task<Resultado<RegistrarDiagnosticoResponse>> Handle(
        RegistrarDiagnosticoCommand request,
        CancellationToken cancellationToken)
    {
        var folio = request.Folio.Trim();

        // Validación dentro de un comando: se lee del Primario.
        var ingreso = await _ingresoRepositorio.ObtenerPorFolioAsync(folio, cancellationToken);

        if (ingreso is null)
        {
            return Resultado<RegistrarDiagnosticoResponse>.Fallo(
                "FOLIO_NO_ENCONTRADO",
                $"No se encontró un ingreso con el folio '{folio}'.");
        }

        if (!ingreso.EstaActivo)
        {
            return Resultado<RegistrarDiagnosticoResponse>.Fallo(
                "INGRESO_NO_ACTIVO",
                "No es posible registrar un diagnóstico en un folio que ya fue egresado.");
        }

        if (ingreso.Estado != EstadoIngresoUrgencias.EnAtencion)
        {
            return Resultado<RegistrarDiagnosticoResponse>.Fallo(
                "VALORACION_NO_INICIADA",
                "Primero se debe iniciar la valoración médica del paciente (CU11).");
        }

        var diagnosticoCatalogo = await _catalogoCie10.ObtenerPorCodigoAsync(request.CodigoCie10, cancellationToken);

        if (diagnosticoCatalogo is null)
        {
            return Resultado<RegistrarDiagnosticoResponse>.Fallo(
                "CIE10_NO_ENCONTRADO",
                $"El código '{request.CodigoCie10.Trim()}' no existe en el catálogo CIE-10.");
        }

        // Un presuntivo puede confirmarse después como definitivo, pero no se repite con la misma certeza.
        var yaRegistrado = ingreso.Diagnosticos.Exists(d =>
            d.Certeza == request.Certeza &&
            string.Equals(d.CodigoCie10, diagnosticoCatalogo.Codigo, StringComparison.OrdinalIgnoreCase));

        if (yaRegistrado)
        {
            return Resultado<RegistrarDiagnosticoResponse>.Fallo(
                "DIAGNOSTICO_DUPLICADO",
                $"El diagnóstico {diagnosticoCatalogo.Codigo} ya está registrado como {request.Certeza} en este folio.");
        }

        // Solo un principal por certeza: así Expediente y Quirófano saben cuál es el diagnóstico principal.
        var principalYaRegistrado = request.Tipo == TipoDiagnostico.Principal &&
            ingreso.Diagnosticos.Exists(d => d.Tipo == TipoDiagnostico.Principal && d.Certeza == request.Certeza);

        if (principalYaRegistrado)
        {
            return Resultado<RegistrarDiagnosticoResponse>.Fallo(
                "DIAGNOSTICO_PRINCIPAL_YA_REGISTRADO",
                $"Este folio ya tiene un diagnóstico principal {request.Certeza}. Registra este como secundario.");
        }

        var registro = new RegistroDiagnostico
        {
            CodigoCie10 = diagnosticoCatalogo.Codigo,
            DescripcionCie10 = diagnosticoCatalogo.Descripcion,
            Tipo = request.Tipo,
            Certeza = request.Certeza,
            Observaciones = request.Observaciones?.Trim(),
            RegistradoPor = _usuarioActual.UsuarioId,
            PersonalUuid = _usuarioActual.PersonalUuid,
            FechaRegistroUtc = DateTimeOffset.UtcNow
        };

        var agregado = await _registroClinicoRepositorio.AgregarDiagnosticoAsync(ingreso.Id, registro, cancellationToken);

        if (!agregado)
        {
            return Resultado<RegistrarDiagnosticoResponse>.Fallo(
                "INGRESO_NO_ACTIVO",
                "El folio fue egresado mientras se registraba el diagnóstico.");
        }

        var respuesta = new RegistrarDiagnosticoResponse(
            registro.Id,
            ingreso.Folio,
            registro.CodigoCie10,
            registro.DescripcionCie10,
            registro.Tipo,
            registro.Certeza,
            registro.FechaRegistroUtc);

        return Resultado<RegistrarDiagnosticoResponse>.Ok(respuesta);
    }
}