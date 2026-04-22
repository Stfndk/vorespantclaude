using FluentValidation;
using Vorespant.Application.Visits.Ports;
using Vorespant.Common;

namespace Vorespant.Application.Visits.Commands;

/// <summary>
/// Input validation for <see cref="RescheduleVisitCommand"/>. Mirrors the
/// CreateVisit rules: UTC offset, minimum lead time, business day.
/// </summary>
public sealed class RescheduleVisitCommandValidator : AbstractValidator<RescheduleVisitCommand>
{
    public RescheduleVisitCommandValidator(IClock clock, IDanishHolidayService holidays)
    {
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(holidays);

        RuleFor(x => x.VisitId)
            .NotEmpty().WithMessage("VisitId is required.");

        RuleFor(x => x.Reason)
            .MaximumLength(500).WithMessage("Reason cannot exceed 500 characters.");

        RuleFor(x => x.NewScheduledForUtc)
            .Must(t => t.Offset == TimeSpan.Zero).WithMessage("NewScheduledForUtc must be UTC.")
            .Must((_, t) => t > clock.UtcNow + CreateVisitCommandValidator.MinimumLeadTime)
            .WithMessage($"NewScheduledForUtc must be at least {CreateVisitCommandValidator.MinimumLeadTime.TotalHours} hours in the future.")
            .MustAsync(async (_, t, ct) =>
            {
                var local = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(t.UtcDateTime, clock.CopenhagenTz));
                return await holidays.IsBusinessDayAsync(local, ct).ConfigureAwait(false);
            })
            .WithMessage("NewScheduledForUtc must fall on a business day.");
    }
}
