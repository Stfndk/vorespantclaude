using FluentValidation;

namespace Vorespant.Application.Visits.Commands;

/// <summary>
/// Input validation for <see cref="CancelVisitCommand"/>. State-machine rules
/// (can the visit actually be cancelled?) live inside the domain aggregate —
/// this validator only guards the input shape.
/// </summary>
public sealed class CancelVisitCommandValidator : AbstractValidator<CancelVisitCommand>
{
    public CancelVisitCommandValidator()
    {
        RuleFor(x => x.VisitId)
            .NotEmpty().WithMessage("VisitId is required.");

        RuleFor(x => x.Reason)
            .MaximumLength(500).WithMessage("Reason cannot exceed 500 characters.");
    }
}
