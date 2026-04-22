using System.Diagnostics.CodeAnalysis;

namespace Vorespant.Common;

/// <summary>
/// Lightweight success/failure discriminated union for command handlers.
/// Avoids throwing for expected failures (validation, not-found, conflict, forbidden).
/// </summary>
/// <remarks>
/// CA1000 is suppressed — the static factory methods on this generic struct are the
/// intended call shape (<c>Result&lt;Order&gt;.Success(order)</c>) and removing them would
/// force callers into verbose constructor invocations that read worse.
/// </remarks>
[SuppressMessage("Design", "CA1000:Do not declare static members on generic types",
    Justification = "Factory methods are the idiomatic call shape for Result<T>.")]
public readonly record struct Result<T>(T? Value, ResultError? Error)
{
    public bool IsSuccess => Error is null;
    public bool IsFailure => Error is not null;

    public static Result<T> Success(T value) => new(value, null);
    public static Result<T> Failure(ResultError error) => new(default, error);
    public static Result<T> Failure(string code, string message) => new(default, new ResultError(code, message));
}

public readonly record struct ResultError(string Code, string Message, IReadOnlyDictionary<string, string[]>? FieldErrors = null);

public static class ResultErrors
{
    public static ResultError NotFound(string what) => new("not_found", $"{what} was not found");
    public static ResultError Conflict(string why) => new("conflict", why);
    public static ResultError Forbidden(string why) => new("forbidden", why);
    public static ResultError Unauthorized(string why) => new("unauthorized", why);
    public static ResultError Validation(IReadOnlyDictionary<string, string[]> fieldErrors)
        => new("validation", "One or more fields are invalid", fieldErrors);
}
