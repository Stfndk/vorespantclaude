using FluentValidation;

namespace Vorespant.Application.Approvals.Commands;

/// <summary>
/// Validates <see cref="DecideApprovalCommand"/>. Notes are optional, but when
/// supplied they must fit in the display/email templates (≤500 chars).
/// </summary>
public sealed class DecideApprovalCommandValidator : AbstractValidator<DecideApprovalCommand>
{
    public DecideApprovalCommandValidator()
    {
        RuleFor(c => c.ApprovalId).NotEmpty();
        RuleFor(c => c.Decision).IsInEnum();

        When(c => c.Note is not null, () =>
        {
            RuleFor(c => c.Note!)
                .MaximumLength(500).WithMessage("Decision note must be 500 characters or fewer.");
        });
    }
}

/// <summary>Validator for <see cref="WithdrawApprovalCommand"/>.</summary>
public sealed class WithdrawApprovalCommandValidator : AbstractValidator<WithdrawApprovalCommand>
{
    public WithdrawApprovalCommandValidator()
    {
        RuleFor(c => c.ApprovalId).NotEmpty();

        When(c => c.Note is not null, () =>
        {
            RuleFor(c => c.Note!)
                .MaximumLength(500).WithMessage("Withdrawal note must be 500 characters or fewer.");
        });
    }
}
