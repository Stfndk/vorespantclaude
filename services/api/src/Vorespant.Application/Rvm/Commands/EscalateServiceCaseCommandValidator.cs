using FluentValidation;

namespace Vorespant.Application.Rvm.Commands;

/// <summary>Structural validation for <see cref="EscalateServiceCaseCommand"/>.</summary>
public sealed class EscalateServiceCaseCommandValidator : AbstractValidator<EscalateServiceCaseCommand>
{
    public EscalateServiceCaseCommandValidator()
    {
        RuleFor(x => x.CaseId).NotEmpty();
        RuleFor(x => x.ActorUserId).NotEmpty();
        RuleFor(x => x.ActorRole).NotEmpty().MaximumLength(32);
        RuleFor(x => x.Reason).MaximumLength(2000);
    }
}
