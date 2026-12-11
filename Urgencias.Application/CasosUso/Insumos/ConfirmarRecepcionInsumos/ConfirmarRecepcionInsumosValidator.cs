using FluentValidation;
using Urgencias.Application.CasosUso.Insumos.SolicitarInsumos;
using Urgencias.Application.Comun.Validacion;

namespace Urgencias.Application.CasosUso.Insumos.ConfirmarRecepcionInsumos;

public sealed class ConfirmarRecepcionInsumosValidator : AbstractValidator<ConfirmarRecepcionInsumosCommand>
{
    public ConfirmarRecepcionInsumosValidator()
    {
        RuleFor(c => c.FolioAlmacen)
            .NotEmpty().WithMessage("El folio de Almacén es obligatorio.")
            .MaximumLength(50)
            .SinOperadoresNoSql();

        RuleFor(c => c.FolioSalida)
            .NotEmpty().WithMessage("El folio de salida es obligatorio.")
            .MaximumLength(50)
            .SinOperadoresNoSql();

        RuleFor(c => c.Partidas)
            .Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage("Indica cuánto se recibió de cada insumo.")
            .Must(p => p.Count <= SolicitarInsumosValidator.MaximoPartidas)
            .WithMessage($"Máximo {SolicitarInsumosValidator.MaximoPartidas} insumos.")
            .Must(p => p.Select(x => x.Clave?.Trim().ToUpperInvariant()).Distinct().Count() == p.Count)
            .WithMessage("No repitas el mismo insumo.");

        RuleForEach(c => c.Partidas).ChildRules(partida =>
        {
            partida.RuleFor(p => p.Clave)
                .NotEmpty().WithMessage("La clave del insumo es obligatoria.")
                .MaximumLength(30)
                .SinOperadoresNoSql();

            partida.RuleFor(p => p.CantidadAceptada)
                .InclusiveBetween(0, SolicitarInsumosValidator.MaximoCantidadPorPartida)
                .WithMessage($"La cantidad aceptada debe estar entre 0 y {SolicitarInsumosValidator.MaximoCantidadPorPartida}.");
        });

        RuleFor(c => c.Observaciones)
            .MaximumLength(500)
            .SinOperadoresNoSql()
            .When(c => !string.IsNullOrWhiteSpace(c.Observaciones));
    }
}
