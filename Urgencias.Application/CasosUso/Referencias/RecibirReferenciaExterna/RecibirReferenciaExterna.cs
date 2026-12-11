using FluentValidation;
using MediatR;
using Urgencias.Application.Comun;
using Urgencias.Application.Comun.Seguridad;
using Urgencias.Application.Comun.Validacion;
using Urgencias.Application.Repositorios;
using Urgencias.Domain.Comun;
using Urgencias.Domain.Constantes;
using Urgencias.Domain.Entidades;
using Urgencias.Domain.Enums;

namespace Urgencias.Application.CasosUso.Referencias.RecibirReferenciaExterna;

/// <summary>
/// CU30: Recibir referencia de paciente enviada por Consulta Externa (POST /api/externa/v1/referencias).
/// - Acepta rol SERVICIO (con módulo CE validado en borde HTTP).
/// - Idempotente por (ModuloOrigen, FolioReferencia): reintentos devuelven el mismo URG-REF-... (200 OK).
/// - El paciente NO se ingresa automáticamente: queda en la bandeja para que Recepción ejecute CU02 y CU03.
/// </summary>
[AutorizarRoles(RolesUrgencias.Servicio)]
public sealed record RecibirReferenciaExternaCommand(
    string ModuloOrigen,
    string FolioReferencia,
    Guid PacienteUuid,
    string Motivo,
    string? Diagnostico,
    string? Prioridad,
    Guid? PersonalUuid,
    string? DiagnosticoCie10 = null)
    : ICommand<Resultado<RecibirReferenciaExternaResponse>>;

public sealed record RecibirReferenciaExternaResponse(
    string FolioSolicitud,
    string Estado,
    DateTime Fecha,
    bool EsNueva);

public sealed class RecibirReferenciaExternaValidator : AbstractValidator<RecibirReferenciaExternaCommand>
{
    public RecibirReferenciaExternaValidator()
    {
        RuleFor(c => c.ModuloOrigen)
            .NotEmpty().WithMessage("El campo moduloOrigen es obligatorio.")
            .MaximumLength(20)
            .SinOperadoresNoSql();

        RuleFor(c => c.FolioReferencia)
            .NotEmpty().WithMessage("El campo folioReferencia es obligatorio.")
            .MaximumLength(80)
            .SinOperadoresNoSql();

        RuleFor(c => c.PacienteUuid)
            .NotEmpty().WithMessage("El pacienteUuid es obligatorio y debe ser un UUID válido.");

        RuleFor(c => c.Motivo)
            .NotEmpty().WithMessage("El motivo de referencia es obligatorio.")
            .MaximumLength(500)
            .SinOperadoresNoSql();

        RuleFor(c => c.Diagnostico)
            .MaximumLength(500)
            .SinOperadoresNoSql()
            .When(c => !string.IsNullOrWhiteSpace(c.Diagnostico));

        RuleFor(c => c.DiagnosticoCie10)
            .Matches(@"^[A-Za-z][0-9]{2}(\.[0-9A-Za-z]{1,4})?$").WithMessage("diagnostico.codigoCie10 no tiene un formato CIE-10 válido (ej. I10).")
            .When(c => !string.IsNullOrWhiteSpace(c.DiagnosticoCie10));

        RuleFor(c => c.Prioridad)
            .MaximumLength(30)
            .SinOperadoresNoSql()
            .When(c => !string.IsNullOrWhiteSpace(c.Prioridad));
    }
}

public sealed class RecibirReferenciaExternaHandler
    : IRequestHandler<RecibirReferenciaExternaCommand, Resultado<RecibirReferenciaExternaResponse>>
{
    private readonly IReferenciaExternaRepositorio _repositorio;
    private readonly IUsuarioActual _usuarioActual;

    public RecibirReferenciaExternaHandler(
        IReferenciaExternaRepositorio repositorio,
        IUsuarioActual usuarioActual)
    {
        _repositorio = repositorio;
        _usuarioActual = usuarioActual;
    }

    public async Task<Resultado<RecibirReferenciaExternaResponse>> Handle(
        RecibirReferenciaExternaCommand request,
        CancellationToken cancellationToken)
    {
        var ahoraLocal = FechaHoraLocal.Ahora();
        var moduloOrigen = request.ModuloOrigen.Trim().ToUpperInvariant();
        var folioRef = request.FolioReferencia.Trim();

        var nuevaReferencia = new ReferenciaExterna
        {
            FolioSolicitud = $"URG-REF-{ahoraLocal:yyyyMMdd}-{Guid.NewGuid().ToString("N")[..8].ToUpperInvariant()}",
            ModuloOrigen = moduloOrigen,
            FolioReferencia = folioRef,
            PacienteUuid = request.PacienteUuid,
            Motivo = request.Motivo.Trim(),
            Diagnostico = request.Diagnostico?.Trim(),
            DiagnosticoCie10 = request.DiagnosticoCie10?.Trim().ToUpperInvariant(),
            Prioridad = string.IsNullOrWhiteSpace(request.Prioridad)
                ? "NORMAL"
                : request.Prioridad.Trim().ToUpperInvariant(),
            MedicoRefiereUuid = request.PersonalUuid ?? _usuarioActual.PersonalUuid,
            Estado = EstadoReferenciaExterna.SOLICITADA,
            FechaRecepcionLocal = ahoraLocal
        };

        var (guardada, creadaNueva) = await _repositorio.CrearSiNoExisteAsync(nuevaReferencia, cancellationToken);

        var respuesta = new RecibirReferenciaExternaResponse(
            guardada.FolioSolicitud,
            guardada.Estado.ToString(),
            guardada.FechaRecepcionLocal,
            creadaNueva);

        return Resultado<RecibirReferenciaExternaResponse>.Ok(respuesta);
    }
}
