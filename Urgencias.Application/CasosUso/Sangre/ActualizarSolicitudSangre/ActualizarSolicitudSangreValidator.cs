using FluentValidation;
using Urgencias.Application.Comun.Validacion;

namespace Urgencias.Application.CasosUso.Sangre.ActualizarSolicitudSangre;

public sealed class ActualizarSolicitudSangreValidator : AbstractValidator<ActualizarSolicitudSangreCommand>
{
    public ActualizarSolicitudSangreValidator()
    {
        RuleFor(c => c.Folio)
            .NotEmpty().WithMessage("El folio de ingreso es obligatorio.")
            .MaximumLength(50)
            .SinOperadoresNoSql();

        RuleFor(c => c.FolioBancoSangre)
            .NotEmpty().WithMessage("El folio de Banco de Sangre es obligatorio.")
            .MaximumLength(50)
            .SinOperadoresNoSql();
    }
}
