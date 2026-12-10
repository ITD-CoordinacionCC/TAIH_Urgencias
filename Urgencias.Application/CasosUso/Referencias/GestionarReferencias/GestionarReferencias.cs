using FluentValidation;
using MediatR;
using Urgencias.Application.Comun;
using Urgencias.Application.Comun.Seguridad;
using Urgencias.Application.Comun.Validacion;
using Urgencias.Application.Repositorios;
using Urgencias.Domain.Comun;
using Urgencias.Domain.Constantes;
using Urgencias.Domain.Enums;

namespace Urgencias.Application.CasosUso.Referencias.GestionarReferencias;

/// <summary>
/// Consulta de estado de una referencia por folio (GET /api/externa/v1/referencias/{folio}).
/// </summary>
[AutorizarRoles(
    RolesUrgencias.Servicio,
    RolesUrgencias.Recepcionista,
    RolesUrgencias.Enfermeria,
    RolesUrgencias.Medico)]
public sealed record ConsultarReferenciaExternaQuery(string FolioSolicitud)
    : IQuery<Resultado<DetalleReferenciaExternaDto>>;

public sealed record DetalleReferenciaExternaDto(
    string FolioSolicitud,
    string ModuloOrigen,
    string FolioReferencia,
    Guid PacienteUuid,
    string Motivo,
    string? Diagnostico,
    string Prioridad,
    Guid? PersonalUuid,
    string Estado,
    DateTime Fecha,
    DateTime? FechaActualizacion,
    string? FolioIngresoAsociado,
    string? ObservacionesRecepcion);

public sealed class ConsultarReferenciaExternaValidator : AbstractValidator<ConsultarReferenciaExternaQuery>
{
    public ConsultarReferenciaExternaValidator()
    {
        RuleFor(q => q.FolioSolicitud)
            .NotEmpty()
            .MaximumLength(60)
            .SinOperadoresNoSql();
    }
}

public sealed class ConsultarReferenciaExternaHandler
    : IRequestHandler<ConsultarReferenciaExternaQuery, Resultado<DetalleReferenciaExternaDto>>
{
    private readonly IReferenciaExternaRepositorio _repositorio;

    public ConsultarReferenciaExternaHandler(IReferenciaExternaRepositorio repositorio)
    {
        _repositorio = repositorio;
    }

    public async Task<Resultado<DetalleReferenciaExternaDto>> Handle(
        ConsultarReferenciaExternaQuery request,
        CancellationToken cancellationToken)
    {
        var referencia = await _repositorio.ObtenerPorFolioSolicitudAsync(
            request.FolioSolicitud.Trim(),
            cancellationToken);

        if (referencia is null)
        {
            return Resultado<DetalleReferenciaExternaDto>.Fallo(
                "REFERENCIA_NO_ENCONTRADA",
                $"No existe ninguna referencia con el folio '{request.FolioSolicitud}'.");
        }

        return Resultado<DetalleReferenciaExternaDto>.Ok(Mapear(referencia));
    }

    internal static DetalleReferenciaExternaDto Mapear(Urgencias.Domain.Entidades.ReferenciaExterna r) =>
        new(
            r.FolioSolicitud,
            r.ModuloOrigen,
            r.FolioReferencia,
            r.PacienteUuid,
            r.Motivo,
            r.Diagnostico,
            r.Prioridad,
            r.MedicoRefiereUuid,
            r.Estado.ToString(),
            r.FechaRecepcionLocal,
            r.FechaActualizacionLocal,
            r.FolioIngresoAsociado,
            r.ObservacionesRecepcion);
}

/// <summary>
/// Lista la bandeja de referencias entrantes para la pantalla de Recepción (Persona C).
/// </summary>
[AutorizarRoles(RolesUrgencias.Recepcionista, RolesUrgencias.Enfermeria, RolesUrgencias.Medico)]
public sealed record ListarBandejaReferenciasQuery(EstadoReferenciaExterna? Estado = null)
    : IQuery<Resultado<IReadOnlyList<DetalleReferenciaExternaDto>>>;

public sealed class ListarBandejaReferenciasHandler
    : IRequestHandler<ListarBandejaReferenciasQuery, Resultado<IReadOnlyList<DetalleReferenciaExternaDto>>>
{
    private readonly IReferenciaExternaRepositorio _repositorio;

    public ListarBandejaReferenciasHandler(IReferenciaExternaRepositorio repositorio)
    {
        _repositorio = repositorio;
    }

    public async Task<Resultado<IReadOnlyList<DetalleReferenciaExternaDto>>> Handle(
        ListarBandejaReferenciasQuery request,
        CancellationToken cancellationToken)
    {
        var lista = await _repositorio.ListarBandejaAsync(request.Estado, cancellationToken);
        IReadOnlyList<DetalleReferenciaExternaDto> resultado = lista
            .Select(ConsultarReferenciaExternaHandler.Mapear)
            .ToList();

        return Resultado<IReadOnlyList<DetalleReferenciaExternaDto>>.Ok(resultado);
    }
}

/// <summary>
/// Permite a Recepción marcar una referencia como RECIBIDA (tras CU02/CU03) o RECHAZADA.
/// </summary>
[AutorizarRoles(RolesUrgencias.Recepcionista)]
public sealed record ActualizarEstadoReferenciaCommand(
    string FolioSolicitud,
    EstadoReferenciaExterna NuevoEstado,
    string? FolioIngresoAsociado = null,
    string? Observaciones = null)
    : ICommand<Resultado<DetalleReferenciaExternaDto>>;

public sealed class ActualizarEstadoReferenciaValidator : AbstractValidator<ActualizarEstadoReferenciaCommand>
{
    public ActualizarEstadoReferenciaValidator()
    {
        RuleFor(c => c.FolioSolicitud)
            .NotEmpty()
            .MaximumLength(60)
            .SinOperadoresNoSql();

        RuleFor(c => c.NuevoEstado)
            .IsInEnum()
            .NotEqual(EstadoReferenciaExterna.SOLICITADA)
            .WithMessage("El nuevo estado debe ser RECIBIDA o RECHAZADA.");

        RuleFor(c => c.FolioIngresoAsociado)
            .MaximumLength(60)
            .SinOperadoresNoSql()
            .When(c => !string.IsNullOrWhiteSpace(c.FolioIngresoAsociado));

        RuleFor(c => c.Observaciones)
            .MaximumLength(400)
            .SinOperadoresNoSql()
            .When(c => !string.IsNullOrWhiteSpace(c.Observaciones));
    }
}

public sealed class ActualizarEstadoReferenciaHandler
    : IRequestHandler<ActualizarEstadoReferenciaCommand, Resultado<DetalleReferenciaExternaDto>>
{
    private readonly IReferenciaExternaRepositorio _repositorio;

    public ActualizarEstadoReferenciaHandler(IReferenciaExternaRepositorio repositorio)
    {
        _repositorio = repositorio;
    }

    public async Task<Resultado<DetalleReferenciaExternaDto>> Handle(
        ActualizarEstadoReferenciaCommand request,
        CancellationToken cancellationToken)
    {
        var referencia = await _repositorio.ObtenerPorFolioSolicitudEscrituraAsync(
            request.FolioSolicitud.Trim(),
            cancellationToken);

        if (referencia is null)
        {
            return Resultado<DetalleReferenciaExternaDto>.Fallo(
                "REFERENCIA_NO_ENCONTRADA",
                $"No existe ninguna referencia con el folio '{request.FolioSolicitud}'.");
        }

        referencia.Estado = request.NuevoEstado;
        referencia.FolioIngresoAsociado = request.FolioIngresoAsociado?.Trim() ?? referencia.FolioIngresoAsociado;
        referencia.ObservacionesRecepcion = request.Observaciones?.Trim() ?? referencia.ObservacionesRecepcion;
        referencia.FechaActualizacionLocal = FechaHoraLocal.Ahora();

        await _repositorio.ActualizarAsync(referencia, cancellationToken);

        return Resultado<DetalleReferenciaExternaDto>.Ok(
            ConsultarReferenciaExternaHandler.Mapear(referencia));
    }
}
