namespace Vorespant.Domain.Visits;

/// <summary>
/// Thrown by the Visit aggregate when a requested transition is not permitted
/// from the current state (e.g. <c>Completed → Cancelled</c>). Mapped to HTTP
/// 409 by the global exception middleware — see <c>GlobalExceptionMiddleware</c>.
/// </summary>
/// <remarks>
/// This is a domain-invariant violation, not a validation error. Validation
/// failures (missing required fields, holiday date, etc.) are raised as
/// <see cref="FluentValidation.ValidationException"/> which the middleware
/// maps to 400 instead.
/// </remarks>
public sealed class VisitStateException : InvalidOperationException
{
    /// <summary>Stable, lowercase code used by the client to branch on.</summary>
    public string Code { get; }

    public VisitStateException(string code, string message)
        : base(message)
    {
        Code = code;
    }
}
