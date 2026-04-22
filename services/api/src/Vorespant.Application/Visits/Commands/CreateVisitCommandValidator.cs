using FluentValidation;
using Vorespant.Application.Visits.Ports;
using Vorespant.Common;

namespace Vorespant.Application.Visits.Commands;

/// <summary>
/// Input validation for <see cref="CreateVisitCommand"/>.
/// </summary>
/// <remarks>
/// Business-day and holiday checks require a round-trip to the cache so they
/// run as async custom rules — FluentValidation's <c>MustAsync</c> is used so
/// a single validation failure produces the familiar RFC 9457 ProblemDetails
/// payload assembled by <c>GlobalExceptionMiddleware</c>.
/// </remarks>
public sealed class CreateVisitCommandValidator : AbstractValidator<CreateVisitCommand>
{
    /// <summary>Minimum lead time — validation rejects anything earlier.</summary>
    public static readonly TimeSpan MinimumLeadTime = TimeSpan.FromHours(12);

    public CreateVisitCommandValidator(IClock clock, IDanishHolidayService holidays)
    {
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(holidays);

        RuleFor(x => x.StoreId)
            .NotEmpty().WithMessage("StoreId is required.");

        RuleFor(x => x.RequestedByUserId)
            .NotEmpty().WithMessage("RequestedByUserId is required.");

        RuleFor(x => x.Notes)
            .MaximumLength(500).WithMessage("Notes cannot exceed 500 characters.");

        RuleFor(x => x.ScheduledForUtc)
            .Must(t => t.Offset == TimeSpan.Zero).WithMessage("ScheduledFor must be UTC.")
            .Must((_, t) => t > clock.UtcNow + MinimumLeadTime)
            .WithMessage($"ScheduledFor must be at least {MinimumLeadTime.TotalHours} hours in the future.")
            .MustAsync(async (_, t, ct) =>
            {
                var local = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(t.UtcDateTime, clock.CopenhagenTz));
                return await holidays.IsBusinessDayAsync(local, ct).ConfigureAwait(false);
            })
            .WithMessage("ScheduledFor must fall on a business day (not a weekend or Danish public holiday).");
    }
}
