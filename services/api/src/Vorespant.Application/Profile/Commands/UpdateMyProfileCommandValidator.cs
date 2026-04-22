using FluentValidation;

namespace Vorespant.Application.Profile.Commands;

/// <summary>
/// Validates the editable-field update. The set of locales is fixed — every new
/// locale needs a matching resource bundle on web + mobile so a free-form
/// string would silently break the UI.
/// </summary>
public sealed class UpdateMyProfileCommandValidator : AbstractValidator<UpdateMyProfileCommand>
{
    /// <summary>Supported locales — extend in lockstep with the i18n catalogue on web + mobile.</summary>
    public static readonly IReadOnlyList<string> SupportedLocales = new[] { "da-DK", "en-GB", "en-US" };

    public UpdateMyProfileCommandValidator()
    {
        When(x => x.DisplayName is not null, () =>
        {
            RuleFor(x => x.DisplayName!)
                .NotEmpty().WithMessage("Display name cannot be blank.")
                .Length(1, 100).WithMessage("Display name must be 1-100 characters.");
        });

        When(x => x.PreferredLocale is not null, () =>
        {
            RuleFor(x => x.PreferredLocale!)
                .Must(v => SupportedLocales.Contains(v))
                .WithMessage($"Locale must be one of: {string.Join(", ", SupportedLocales)}.");
        });

        When(x => x.DefaultStoreId is not null, () =>
        {
            RuleFor(x => x.DefaultStoreId!)
                .NotEmpty().WithMessage("Default store id cannot be blank when supplied.");
        });
    }
}
