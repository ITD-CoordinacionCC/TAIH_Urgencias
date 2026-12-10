using System.Text.RegularExpressions;
using FluentValidation;
using Urgencias.Application.Comun.Validacion;
using Urgencias.Application.ModulosExternos.Contratos;

namespace Urgencias.Application.CasosUso.Traslado.EnviarSolicitudCirugia;

public sealed partial class EnviarSolicitudCirugiaValidator : AbstractValidator<EnviarSolicitudCirugiaCommand>
{
    // Formato CIE-10: letra, dos dígitos y opcionalmente punto con 1 a 4 caracteres (ej. K35.8).
    [GeneratedRegex(@"^[A-Z][0-9]{2}(\.[0-9A-Z]{1,4})?$", RegexOptions.CultureInvariant)]
    private static partial Regex Cie10Regex();

    public EnviarSolicitudCirugiaValidator()
    {
        RuleFor(c => c.Folio)
            .NotEmpty().WithMessage("El folio de ingreso es obligatorio.")
            .MaximumLength(30).WithMessage("El folio no puede exceder 30 caracteres (contrato).")
            .SinOperadoresNoSql();

        RuleFor(c => c.ClaveProcedimiento)
            .NotEmpty().WithMessage("La clave de procedimiento es obligatoria.")
            .MaximumLength(30)
            .SinOperadoresNoSql();

        RuleFor(c => c.Diagnostico)
            .NotEmpty().WithMessage("El diagnóstico es obligatorio.")
            .MaximumLength(500)
            .SinOperadoresNoSql();

        RuleFor(c => c.Cie10)
            .NotEmpty().WithMessage("El código CIE-10 es obligatorio.")
            .Must(v => v is not null && Cie10Regex().IsMatch(v.Trim().ToUpperInvariant()))
            .WithMessage("El código CIE-10 no tiene un formato válido (ejemplo: K35.8).");

        RuleFor(c => c.TipoCirugia)
            .IsInEnum().WithMessage("El tipo de cirugía debe ser URGENTE o EMERGENCIA.");

        When(c => c.RequiereSangre, () =>
        {
            RuleFor(c => c.ComponenteSangre)
                .NotEmpty().WithMessage("Si la cirugía requiere sangre, indica el componente.")
                .Must(v => v is not null && CatalogoSangreQuirofano.Componentes.Contains(v))
                .WithMessage("El componente de sangre no está en el catálogo de Quirófano.");

            RuleFor(c => c.UnidadesSangre)
                .NotNull().WithMessage("Si la cirugía requiere sangre, indica cuántas unidades.")
                .InclusiveBetween(1, 20).WithMessage("Las unidades de sangre deben estar entre 1 y 20.");
        });

        When(c => !c.RequiereSangre, () =>
        {
            RuleFor(c => c.ComponenteSangre)
                .Null().WithMessage("Si la cirugía no requiere sangre, el componente debe ir vacío.");
            RuleFor(c => c.UnidadesSangre)
                .Null().WithMessage("Si la cirugía no requiere sangre, las unidades deben ir vacías.");
        });
    }
}
