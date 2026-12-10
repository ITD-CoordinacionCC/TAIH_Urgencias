using FluentValidation;
using Urgencias.Application.Comun.Validacion;

namespace Urgencias.Application.CasosUso.Traslado.ConsultarSolicitudCirugia;

public sealed class ConsultarSolicitudCirugiaValidator : AbstractValidator<ConsultarSolicitudCirugiaQuery>
{
    public ConsultarSolicitudCirugiaValidator()
    {
        RuleFor(q => q.FolioSolicitud)
            .NotEmpty().WithMessage("El folio de la solicitud de Quirófano es obligatorio.")
            .MaximumLength(30)
            .Matches("^[A-Za-z0-9-]+$").WithMessage("El folio solo puede contener letras, números y guiones.")
            .SinOperadoresNoSql();
    }
}
