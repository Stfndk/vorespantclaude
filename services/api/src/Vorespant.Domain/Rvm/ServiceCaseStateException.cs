namespace Vorespant.Domain.Rvm;

/// <summary>
/// Thrown when a <see cref="ServiceCase"/> is asked to transition from an
/// illegal state (e.g. re-opening a Closed case, cancelling something already
/// Cancelled). Mapped by the global middleware to <c>409 Conflict</c> with
/// the <see cref="Code"/> surfaced in ProblemDetails <c>type</c>.
/// </summary>
public sealed class ServiceCaseStateException : Exception
{
    public string Code { get; }

    public ServiceCaseStateException(string code, string message) : base(message)
    {
        Code = code;
    }
}
