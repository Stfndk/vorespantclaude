namespace Vorespant.Application.Rvm.Ports;

/// <summary>
/// Port for the Tomra DIS (Device Integration Service) adapter. The real
/// implementation lives in COMP-007 (Tomra DIS Integration worker) and
/// invokes the DIS REST API over mTLS. A stub lives in
/// <c>Vorespant.Infrastructure.Rvm.StubDisAdapter</c> until then — the stub
/// returns synthetic responses and logs a warning so anyone running the API
/// in isolation (local dev, integration tests) can exercise the full reset
/// / case-create flow without the real DIS.
/// </summary>
public interface IDisAdapter
{
    /// <summary>
    /// Request a remote reset of the named RVM. The adapter is expected to
    /// return quickly — long-running DIS operations are modelled by the
    /// worker polling and stamping the outcome on the reset row later.
    /// </summary>
    /// <returns>
    /// <see cref="DisResetResponse"/> with <c>Accepted=true</c> when DIS
    /// accepted the request (result still async), or <c>Accepted=false</c>
    /// with a populated <c>FailureReason</c> when DIS rejected it inline
    /// (e.g. RVM offline, authentication failure).
    /// </returns>
    Task<DisResetResponse> SendRvmResetAsync(
        string rvmSerial,
        Guid resetId,
        CancellationToken ct = default);

    /// <summary>
    /// Mirror a new service case into Tomra's ticket system. Returns the
    /// Tomra ticket id so the API can attach it to the ServiceCase row.
    /// </summary>
    /// <returns>
    /// <see cref="DisTicketResponse"/> with <c>TicketId</c> on success, or
    /// <c>FailureReason</c> populated on inline failure. Failures must NOT
    /// roll back the service case creation — the local case is the source
    /// of truth; the DIS sync can be retried by the Tomra Mirror worker.
    /// </returns>
    Task<DisTicketResponse> CreateTicketAsync(
        Guid caseId,
        Guid storeId,
        string rvmSerial,
        string description,
        CancellationToken ct = default);
}

/// <summary>
/// Response payload from <see cref="IDisAdapter.SendRvmResetAsync"/>.
/// </summary>
/// <param name="Accepted">True when DIS accepted the reset request.</param>
/// <param name="FailureReason">Populated when <paramref name="Accepted"/> is false.</param>
public sealed record DisResetResponse(bool Accepted, string? FailureReason);

/// <summary>
/// Response payload from <see cref="IDisAdapter.CreateTicketAsync"/>.
/// </summary>
/// <param name="TicketId">Tomra-assigned ticket id; null on failure.</param>
/// <param name="FailureReason">Populated when <paramref name="TicketId"/> is null.</param>
public sealed record DisTicketResponse(string? TicketId, string? FailureReason);
