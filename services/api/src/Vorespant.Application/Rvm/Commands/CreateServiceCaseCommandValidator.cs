using FluentValidation;

namespace Vorespant.Application.Rvm.Commands;

/// <summary>Structural validation for <see cref="CreateServiceCaseCommand"/>.</summary>
public sealed class CreateServiceCaseCommandValidator : AbstractValidator<CreateServiceCaseCommand>
{
    public CreateServiceCaseCommandValidator()
    {
        RuleFor(x => x.StoreId).NotEmpty();
        RuleFor(x => x.RvmSerial).NotEmpty().MaximumLength(64);
        RuleFor(x => x.Description).NotEmpty().MaximumLength(2000);
        RuleFor(x => x.OpenedByUserId).NotEmpty();
    }
}
