using FluentValidation;
using Urgencias.Application.CasosUso.Sangre.SolicitarSangreEstabilizacion;
using Urgencias.Application.Comun.Validacion;

namespace Urgencias.Application.CasosUso.Sangre.SolicitarAdicionalesSangre;

public sealed class SolicitarAdicionalesSangreValidator : AbstractValidator<SolicitarAdicionalesSangreCommand>
{
    public SolicitarAdicionalesSangreValidator()
    {
        RuleFor(c => c.Folio)
            .NotEmpty().WithMessage("El folio de ingreso es obligatorio.")
            .MaximumLength(50)
            .SinOperadoresNoSql();

        RuleFor(c => c.FolioBancoSangre)
            .NotEmpty().WithMessage("El folio de Banco de Sangre es obligatorio.")
            .MaximumLength(50)
            .SinOperadoresNoSql();

        RuleFor(c => c.Cantidad)
            .InclusiveBetween(1, SolicitarSangreEstabilizacionValidator.MaximoUnidadesPorSolicitud)
            .WithMessage($"La cantidad debe estar entre 1 y {SolicitarSangreEstabilizacionValidator.MaximoUnidadesPorSolicitud} unidades.");

        RuleFor(c => c.UidAdicional)
            .Must(uid => uid is null || uid != Guid.Empty)
            .WithMessage("El UID de la petición de adicionales no es válido.");
    }
}
