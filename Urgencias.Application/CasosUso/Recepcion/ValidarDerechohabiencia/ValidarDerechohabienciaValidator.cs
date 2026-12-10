using FluentValidation;
using Urgencias.Application.Comun.Validacion;

namespace Urgencias.Application.CasosUso.Recepcion.ValidarDerechohabiencia;

public sealed class ValidarDerechohabienciaValidator : AbstractValidator<ValidarDerechohabienciaCommand>
{
    public ValidarDerechohabienciaValidator()
    {
        RuleFor(c => c.PacienteUuid)
            .NotEmpty()
            .WithMessage("El UUID del paciente es obligatorio y no puede ser vacío.");

        RuleFor(c => c.ObservacionesMotivoRechazo)
            .MaximumLength(300)
            .SinOperadoresNoSql()
            .When(c => !string.IsNullOrWhiteSpace(c.ObservacionesMotivoRechazo));
    }
}
