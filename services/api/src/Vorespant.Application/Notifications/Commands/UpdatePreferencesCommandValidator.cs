using FluentValidation;
using Vorespant.Application.Profile.Dtos;

namespace Vorespant.Application.Notifications.Commands;

/// <summary>
/// Validates <see cref="UpdatePreferencesCommand"/>. Every entry must carry a
/// known category, at least one known channel, and a known severity. Quiet
/// hours must be HH:mm or omitted.
/// </summary>
public sealed class UpdatePreferencesCommandValidator : AbstractValidator<UpdatePreferencesCommand>
{
    public UpdatePreferencesCommandValidator()
    {
        RuleFor(c => c.Preferences)
            .NotNull().WithMessage("Preferences payload is required.")
            .Must(p => p.Count is > 0 and <= 32)
            .WithMessage("Preferences must contain between 1 and 32 entries.");

        RuleForEach(c => c.Preferences).SetValidator(new NotificationPreferenceValidator());
    }

    private sealed class NotificationPreferenceValidator : AbstractValidator<NotificationPreferenceDto>
    {
        public NotificationPreferenceValidator()
        {
            RuleFor(p => p.Category)
                .NotEmpty()
                .Must(NotificationCategories.IsKnown)
                .WithMessage($"Category must be one of: {string.Join(", ", NotificationCategories.All)}.");

            RuleFor(p => p.MinimumSeverity)
                .NotEmpty()
                .Must(NotificationSeverities.IsKnown)
                .WithMessage($"Minimum severity must be one of: {string.Join(", ", NotificationSeverities.All)}.");

            RuleFor(p => p.Channels)
                .NotNull()
                .Must(list => list is not null && list.Count > 0)
                .WithMessage("At least one channel is required.")
                .Must(list => list is not null && list.All(NotificationChannels.IsKnown))
                .WithMessage($"Channels must be from: {string.Join(", ", NotificationChannels.All)}.");

            When(p => !string.IsNullOrWhiteSpace(p.QuietHoursStart)
                   || !string.IsNullOrWhiteSpace(p.QuietHoursEnd), () =>
            {
                RuleFor(p => p.QuietHoursStart!)
                    .Matches(@"^\d{2}:\d{2}$")
                    .WithMessage("Quiet-hours start must be HH:mm.");

                RuleFor(p => p.QuietHoursEnd!)
                    .Matches(@"^\d{2}:\d{2}$")
                    .WithMessage("Quiet-hours end must be HH:mm.");
            });
        }
    }
}
