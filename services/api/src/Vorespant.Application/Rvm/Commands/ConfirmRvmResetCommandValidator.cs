using FluentValidation;

namespace Vorespant.Application.Rvm.Commands;

/// <summary>
/// Structural validation for <see cref="ConfirmRvmResetCommand"/>. Business
/// rules (GAP-003 quota, RVM existence) are handled inside the handler —
/// they need DB access and are distinct from shape validation.
/// </summary>
public sealed class ConfirmRvmResetCommandValidator : AbstractValidator<ConfirmRvmResetCommand>
{
    public ConfirmRvmResetCommandValidator()
    {
        RuleFor(x => x.StoreId).NotEmpty();
        RuleFor(x => x.RvmSerial).NotEmpty().MaximumLength(64);
        RuleFor(x => x.ActorUserId).NotEmpty();
        RuleFor(x => x.ActorRole).NotEmpty().MaximumLength(32);
    }
}
