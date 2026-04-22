using FluentValidation;

namespace Vorespant.Application.Visits.Commands;

/// <summary>
/// Input validation for <see cref="ApproveVisitCommand"/>. The
/// staff-only check is enforced by the handler, not here — validators don't
/// see the <c>IUserContext</c> and mixing authZ into them muddies the
/// ProblemDetails payload (422 vs 403).
/// </summary>
public sealed class ApproveVisitCommandValidator : AbstractValidator<ApproveVisitCommand>
{
    public ApproveVisitCommandValidator()
    {
        RuleFor(x => x.VisitId)
            .NotEmpty().WithMessage("VisitId is required.");

        RuleFor(x => x.Reason)
            .MaximumLength(500).WithMessage("Reason cannot exceed 500 characters.");
    }
}
