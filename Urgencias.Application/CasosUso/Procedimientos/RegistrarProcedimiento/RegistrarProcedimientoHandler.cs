using MediatR;
using Urgencias.Application.Comun;
using Urgencias.Application.Comun.Seguridad;
using Urgencias.Application.Repositorios;
using Urgencias.Domain.Entidades;
using Urgencias.Domain.Enums;

namespace Urgencias.Application.CasosUso.Procedimientos.RegistrarProcedimiento;

public sealed class RegistrarProcedimientoHandler
    : IRequestHandler<RegistrarProcedimientoCommand, Resultado<RegistrarProcedimientoResponse>>
{
    private readonly IIngresoUrgenciasRepositorio _ingresoRepositorio;
    private readonly IRegistroClinicoRepositorio _registroClinicoRepositorio;
    private readonly IUsuarioActual _usuarioActual;

    public RegistrarProcedimientoHandler(
        IIngresoUrgenciasRepositorio ingresoRepositorio,
        IRegistroClinicoRepositorio registroClinicoRepositorio,
        IUsuarioActual usuarioActual)
    {
        _ingresoRepositorio = ingresoRepositorio;
        _registroClinicoRepositorio = registroClinicoRepositorio;
        _usuarioActual = usuarioActual;
    }

    public async Task<Resultado<RegistrarProcedimientoResponse>> Handle(
        RegistrarProcedimientoCommand request,
        CancellationToken cancellationToken)
    {
        var folio = request.Folio.Trim();

        // Validación dentro de un comando: se lee del Primario.
        var ingreso = await _ingresoRepositorio.ObtenerPorFolioAsync(folio, cancellationToken);

        if (ingreso is null)
        {
            return Resultado<RegistrarProcedimientoResponse>.Fallo(
                "FOLIO_NO_ENCONTRADO",
                $"No se encontró un ingreso con el folio '{folio}'.");
        }

        if (!ingreso.EstaActivo)
        {
            return Resultado<RegistrarProcedimientoResponse>.Fallo(
                "INGRESO_NO_ACTIVO",
                "No es posible registrar procedimientos en un folio que ya fue egresado.");
        }

        if (ingreso.Estado != EstadoIngresoUrgencias.EnAtencion)
        {
            return Resultado<RegistrarProcedimientoResponse>.Fallo(
                "VALORACION_NO_INICIADA",
                "Primero se debe iniciar la valoración médica del paciente (CU11).");
        }

        var procedimiento = new RegistroProcedimiento
        {
            Tipo = request.Tipo,
            Descripcion = request.Descripcion?.Trim(),
            RegionAnatomica = request.RegionAnatomica?.Trim(),
            Observaciones = request.Observaciones?.Trim(),
            RegistradoPor = _usuarioActual.UsuarioId,
            RolRegistro = _usuarioActual.Rol ?? string.Empty,
            PersonalUuid = _usuarioActual.PersonalUuid,
            FechaRegistroUtc = DateTimeOffset.UtcNow
        };

        var agregado = await _registroClinicoRepositorio.AgregarProcedimientoAsync(ingreso.Id, procedimiento, cancellationToken);

        if (!agregado)
        {
            return Resultado<RegistrarProcedimientoResponse>.Fallo(
                "INGRESO_NO_ACTIVO",
                "El folio cambió de estado mientras se registraba el procedimiento.");
        }

        var respuesta = new RegistrarProcedimientoResponse(
            procedimiento.Id,
            ingreso.Folio,
            procedimiento.Tipo,
            procedimiento.Descripcion,
            procedimiento.FechaRegistroUtc);

        return Resultado<RegistrarProcedimientoResponse>.Ok(respuesta);
    }
}
