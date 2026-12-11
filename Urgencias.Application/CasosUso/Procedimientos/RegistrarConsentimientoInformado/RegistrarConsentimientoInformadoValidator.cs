using FluentValidation;
using Urgencias.Application.Comun.Validacion;
using Urgencias.Domain.Enums;

namespace Urgencias.Application.CasosUso.Procedimientos.RegistrarConsentimientoInformado;

public sealed class RegistrarConsentimientoInformadoValidator : AbstractValidator<RegistrarConsentimientoInformadoCommand>
{
    public RegistrarConsentimientoInformadoValidator()
    {
        RuleFor(c => c.Folio)
            .NotEmpty().WithMessage("El folio de ingreso es obligatorio.")
            .MaximumLength(50)
            .SinOperadoresNoSql();

        // Misma regla que la clave de procedimiento de CU24.
        RuleFor(c => c.ClaveProcedimiento)
            .NotEmpty().WithMessage("La clave de procedimiento es obligatoria.")
            .MaximumLength(30)
            .SinOperadoresNoSql();

        RuleFor(c => c.ActoAutorizado)
            .NotEmpty().WithMessage("Describe el acto autorizado.")
            .MaximumLength(300)
            .SinOperadoresNoSql();

        RuleFor(c => c.RiesgosYBeneficios)
            .NotEmpty().WithMessage("Anota los riesgos y beneficios que se explicaron.")
            .MaximumLength(2000)
            .SinOperadoresNoSql();

        RuleFor(c => c.Otorgante)
            .IsInEnum().WithMessage("Quién otorga el consentimiento no es válido.");

        RuleFor(c => c.NombreOtorgante)
            .NotEmpty().WithMessage("El nombre completo de quien otorga es obligatorio.")
            .MaximumLength(150)
            .SinOperadoresNoSql();

        RuleFor(c => c.Parentesco)
            .NotEmpty().WithMessage("Indica el parentesco del familiar.")
            .When(c => c.Otorgante == OtorganteConsentimiento.Familiar);

        RuleFor(c => c.Parentesco)
            .MaximumLength(50)
            .SinOperadoresNoSql()
            .When(c => !string.IsNullOrWhiteSpace(c.Parentesco));

        // NOM-004 10.1.1.8: firma el paciente si su estado lo permite.
        RuleFor(c => c.MotivoNoFirmaPaciente)
            .NotEmpty().WithMessage("Indica por qué no firma el paciente.")
            .When(c => c.Otorgante != OtorganteConsentimiento.Paciente);

        RuleFor(c => c.MotivoNoFirmaPaciente)
            .MaximumLength(500)
            .SinOperadoresNoSql()
            .When(c => !string.IsNullOrWhiteSpace(c.MotivoNoFirmaPaciente));

        // NOM-004 10.1.1.10: dos testigos.
        RuleFor(c => c.Testigo1)
            .NotEmpty().WithMessage("El nombre del primer testigo es obligatorio.")
            .MaximumLength(150)
            .SinOperadoresNoSql();

        RuleFor(c => c.Testigo2)
            .NotEmpty().WithMessage("El nombre del segundo testigo es obligatorio.")
            .MaximumLength(150)
            .SinOperadoresNoSql()
            .Must((c, testigo2) => !string.Equals(c.Testigo1?.Trim(), testigo2?.Trim(), StringComparison.OrdinalIgnoreCase))
            .WithMessage("Los dos testigos deben ser personas distintas.");

        RuleFor(c => c.FirmadoEnPapel)
            .Equal(true).WithMessage("Registra el consentimiento cuando la carta ya esté firmada.");
    }
}
