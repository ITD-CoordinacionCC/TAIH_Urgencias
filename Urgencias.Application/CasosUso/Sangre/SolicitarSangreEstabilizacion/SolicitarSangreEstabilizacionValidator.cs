using FluentValidation;
using Urgencias.Application.Comun.Validacion;

namespace Urgencias.Application.CasosUso.Sangre.SolicitarSangreEstabilizacion;

public sealed class SolicitarSangreEstabilizacionValidator : AbstractValidator<SolicitarSangreEstabilizacionCommand>
{
    /// <summary>Límite local por solicitud (suposición, Banco no lo ha definido). Más unidades van como adicionales.</summary>
    public const int MaximoUnidadesPorSolicitud = 10;

    public SolicitarSangreEstabilizacionValidator()
    {
        RuleFor(c => c.Folio)
            .NotEmpty().WithMessage("El folio de ingreso es obligatorio.")
            .MaximumLength(50)
            .SinOperadoresNoSql();

        RuleFor(c => c.Componente)
            .IsInEnum().WithMessage("El componente debe ser Eritrocitos, PlasmaFrescoCongelado, Plaquetas o Crioprecipitado.");

        RuleFor(c => c.Prioridad)
            .IsInEnum().WithMessage("La prioridad debe ser Normal o Urgente.");

        RuleFor(c => c.Cantidad)
            .InclusiveBetween(1, MaximoUnidadesPorSolicitud)
            .WithMessage($"La cantidad debe estar entre 1 y {MaximoUnidadesPorSolicitud} unidades.");
    }
}
