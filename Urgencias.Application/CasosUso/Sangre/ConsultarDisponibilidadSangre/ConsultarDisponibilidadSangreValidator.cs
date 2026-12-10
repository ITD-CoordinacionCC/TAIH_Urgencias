using FluentValidation;
using Urgencias.Application.Comun.Validacion;

namespace Urgencias.Application.CasosUso.Sangre.ConsultarDisponibilidadSangre;

public sealed class ConsultarDisponibilidadSangreValidator : AbstractValidator<ConsultarDisponibilidadSangreQuery>
{
    public ConsultarDisponibilidadSangreValidator()
    {
        RuleFor(q => q.Folio)
            .NotEmpty().WithMessage("El folio de ingreso es obligatorio.")
            .MaximumLength(50)
            .SinOperadoresNoSql();

        RuleFor(q => q.Componente)
            .IsInEnum().WithMessage("El componente debe ser Eritrocitos, PlasmaFrescoCongelado, Plaquetas o Crioprecipitado.");
    }
}
