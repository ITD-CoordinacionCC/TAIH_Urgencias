using FluentValidation;
using Urgencias.Application.Comun.Validacion;

namespace Urgencias.Application.CasosUso.Imagenologia.ConsultarEstudioImagen;

public sealed class ConsultarEstudioImagenValidator : AbstractValidator<ConsultarEstudioImagenQuery>
{
    public ConsultarEstudioImagenValidator()
    {
        RuleFor(q => q.FolioSolicitud)
            .NotEmpty().WithMessage("El folio de Imagenología es obligatorio.")
            .MaximumLength(50)
            .SinOperadoresNoSql();
    }
}
