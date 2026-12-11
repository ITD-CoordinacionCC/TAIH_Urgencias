using FluentValidation;
using Urgencias.Application.Comun.Validacion;

namespace Urgencias.Application.CasosUso.Medicamentos.PrescribirMedicamento;

public sealed class PrescribirMedicamentoValidator : AbstractValidator<PrescribirMedicamentoCommand>
{
    private const int MaximoPartidas = 10;
    private const int MaximoCantidadPorPartida = 999;

    public PrescribirMedicamentoValidator()
    {
        RuleFor(c => c.Folio)
            .NotEmpty().WithMessage("El folio de ingreso es obligatorio.")
            .MaximumLength(50)
            .SinOperadoresNoSql();

        RuleFor(c => c.Partidas)
            .Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage("Agrega al menos un medicamento a la receta.")
            .Must(p => p.Count <= MaximoPartidas)
            .WithMessage($"Máximo {MaximoPartidas} medicamentos por receta.")
            .Must(p => p.Select(x => x.ClaveCuadroBasico?.Trim().ToUpperInvariant()).Distinct().Count() == p.Count)
            .WithMessage("No repitas el mismo medicamento: ajusta la cantidad en una sola partida.");

        RuleForEach(c => c.Partidas).ChildRules(partida =>
        {
            partida.RuleFor(p => p.ClaveCuadroBasico)
                .NotEmpty().WithMessage("La clave del Cuadro Básico es obligatoria.")
                .MaximumLength(30)
                .SinOperadoresNoSql();

            partida.RuleFor(p => p.Dosis)
                .NotEmpty().WithMessage("La dosis es obligatoria (por ejemplo: 1 g).")
                .MaximumLength(50)
                .SinOperadoresNoSql();

            partida.RuleFor(p => p.Via)
                .IsInEnum().WithMessage("La vía de administración no es válida.");

            partida.RuleFor(p => p.Frecuencia)
                .NotEmpty().WithMessage("La frecuencia es obligatoria (por ejemplo: cada 8 horas).")
                .MaximumLength(100)
                .SinOperadoresNoSql();

            partida.RuleFor(p => p.Cantidad)
                .InclusiveBetween(1, MaximoCantidadPorPartida)
                .WithMessage($"La cantidad debe estar entre 1 y {MaximoCantidadPorPartida}.");
        });

        RuleFor(c => c.Indicaciones)
            .MaximumLength(1000)
            .SinOperadoresNoSql()
            .When(c => !string.IsNullOrWhiteSpace(c.Indicaciones));

        RuleFor(c => c.JustificacionAlergia)
            .NotEmpty()
            .WithMessage("Para prescribir pese a una alergia registrada escribe la justificación.")
            .When(c => c.ConfirmarPeseAAlergia);

        RuleFor(c => c.JustificacionAlergia)
            .MaximumLength(500)
            .SinOperadoresNoSql()
            .When(c => !string.IsNullOrWhiteSpace(c.JustificacionAlergia));

        RuleFor(c => c.BorradorId)
            .Must(id => id is null || id != Guid.Empty)
            .WithMessage("El borradorId no es válido.");
    }
}
