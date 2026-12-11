using FluentValidation;
using Urgencias.Application.Comun.Validacion;

namespace Urgencias.Application.CasosUso.SolicitudesExternas.ActualizarEstadoSolicitudes;

public sealed class ActualizarEstadoSolicitudesValidator : AbstractValidator<ActualizarEstadoSolicitudesCommand>
{
    public ActualizarEstadoSolicitudesValidator()
    {
        RuleFor(c => c.Folio)
            .NotEmpty().WithMessage("El folio de ingreso es obligatorio.")
            .MaximumLength(50)
            .SinOperadoresNoSql();
    }
}
