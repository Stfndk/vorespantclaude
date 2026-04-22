using Microsoft.Extensions.Logging;
using Vorespant.Application.Rvm.Ports;

namespace Vorespant.Infrastructure.Rvm;

/// <summary>
/// Placeholder <see cref="IDisAdapter"/> implementation. Always returns a
/// synthetic success response and logs a warning so anyone running the API
/// in isolation (local dev, integration tests, or prior to COMP-007 landing)
/// can exercise the reset and case-creation flows.
/// </summary>
/// <remarks>
/// The real adapter lives in the <c>services/dis-adapter</c> component
/// (COMP-007) and will be wired via an <c>HttpClient</c> typed client calling
/// Tomra DIS over mTLS with Key Vault-managed certs. When that ships, swap
/// this registration for the real typed-client DI in <c>RvmModuleRegistration</c>.
/// </remarks>
public sealed class StubDisAdapter : IDisAdapter
{
    private readonly ILogger<StubDisAdapter> _log;

    public StubDisAdapter(ILogger<StubDisAdapter> log)
    {
        _log = log ?? throw new ArgumentNullException(nameof(log));
    }

    /// <inheritdoc />
    public Task<DisResetResponse> SendRvmResetAsync(string rvmSerial, Guid resetId, CancellationToken ct = default)
    {
        _log.LogWarning(
            "[STUB] DIS adapter pretending to accept reset for RVM {Serial} (resetId {ResetId}); real implementation in COMP-007",
            rvmSerial, resetId);
        return Task.FromResult(new DisResetResponse(Accepted: true, FailureReason: null));
    }

    /// <inheritdoc />
    public Task<DisTicketResponse> CreateTicketAsync(
        Guid caseId,
        Guid storeId,
        string rvmSerial,
        string description,
        CancellationToken ct = default)
    {
        var syntheticTicket = $"stub-{Guid.NewGuid():N}"[..16];
        _log.LogWarning(
            "[STUB] DIS adapter minting synthetic Tomra ticket {Ticket} for case {CaseId} (store {StoreId}, RVM {Serial}); real implementation in COMP-007",
            syntheticTicket, caseId, storeId, rvmSerial);
        return Task.FromResult(new DisTicketResponse(TicketId: syntheticTicket, FailureReason: null));
    }
}
