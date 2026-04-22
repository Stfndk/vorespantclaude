using System.Data;
using Vorespant.Application.Visits.Ports;
using Vorespant.Domain.Visits;
using DataVisitRepository = Vorespant.Data.Repositories.VisitRepository;

namespace Vorespant.Infrastructure.Visits;

/// <summary>
/// Adapter that maps the shared <c>Vorespant.Data</c> entity to the
/// <see cref="Visit"/> domain aggregate. Handlers consume the aggregate; only
/// this adapter knows about the persistence model.
/// </summary>
public sealed class VisitRepository : IVisitRepository
{
    private readonly DataVisitRepository _inner;

    public VisitRepository(DataVisitRepository inner)
    {
        _inner = inner ?? throw new ArgumentNullException(nameof(inner));
    }

    /// <inheritdoc />
    public async Task<Visit?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        var entity = await _inner.GetByIdAsync(id, ct).ConfigureAwait(false);
        return entity is null ? null : Map(entity);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<Visit>> GetForStoreByRangeAsync(
        Guid storeId, DateTimeOffset fromUtc, DateTimeOffset untilUtc, CancellationToken ct = default)
    {
        var rows = await _inner.GetForStoreByRangeAsync(storeId, fromUtc, untilUtc, ct).ConfigureAwait(false);
        return rows.Select(Map).ToList();
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<Visit>> GetUpcomingForStoreAsync(
        Guid storeId, int windowDays, CancellationToken ct = default)
    {
        var rows = await _inner.GetUpcomingForStoreAsync(storeId, windowDays, ct).ConfigureAwait(false);
        return rows.Select(Map).ToList();
    }

    /// <inheritdoc />
    public Task<int> CountForStoreOnDayAsync(Guid storeId, DateTimeOffset dayStartUtc, CancellationToken ct = default)
        => _inner.CountForStoreOnDayAsync(storeId, dayStartUtc, ct);

    /// <inheritdoc />
    public async Task<Guid> InsertAsync(
        Visit visit,
        IDbConnection connection,
        IDbTransaction transaction,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(visit);
        var entity = MapToEntity(visit);
        var id = await _inner.InsertAsync(entity, connection, transaction, ct).ConfigureAwait(false);
        return id;
    }

    /// <inheritdoc />
    public Task<bool> UpdateAsync(
        Visit visit,
        IDbConnection connection,
        IDbTransaction transaction,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(visit);
        var entity = MapToEntity(visit);
        return _inner.UpdateAsync(entity, connection, transaction, ct);
    }

    /// <summary>
    /// Persist the aggregate state back onto the row model. Translates the
    /// domain status + approval state into the two persisted columns
    /// (<c>Status</c>, <c>ApprovalStatus</c>) per the mapping table in the
    /// V0004 migration's CHECK constraint.
    /// </summary>
    private static Data.Entities.Visit MapToEntity(Visit v)
    {
        var (status, approvalStatus) = MapStatus(v.Status);
        return new Data.Entities.Visit
        {
            Id = v.Id,
            StoreId = v.StoreId,
            ScheduledFor = v.ScheduledFor,
            Status = status,
            ApprovalStatus = approvalStatus,
            RequestedByUserId = v.RequestedByUserId,
            Notes = v.Notes,
            AutoApprovedAt = v.AutoApprovedAt,
            RowVersion = v.RowVersion ?? Array.Empty<byte>(),
        };
    }

    private static Visit Map(Data.Entities.Visit e) =>
        Visit.Hydrate(
            id: e.Id,
            storeId: e.StoreId,
            scheduledFor: e.ScheduledFor,
            status: MapDomainStatus(e.Status, e.ApprovalStatus),
            requestedByUserId: e.RequestedByUserId ?? Guid.Empty,
            notes: e.Notes,
            autoApprovedAt: e.AutoApprovedAt,
            rowVersion: e.RowVersion);

    /// <summary>Domain state → (Status, ApprovalStatus) pair written to SQL.</summary>
    private static (string Status, string? ApprovalStatus) MapStatus(VisitDomainStatus s) => s switch
    {
        VisitDomainStatus.Requested       => ("scheduled", "pending-approval"),
        VisitDomainStatus.PendingApproval => ("scheduled", "pending-approval"),
        VisitDomainStatus.AutoApproved    => ("scheduled", "auto-approved"),
        VisitDomainStatus.Scheduled       => ("scheduled", "approved"),
        VisitDomainStatus.Completed       => ("completed", "approved"),
        VisitDomainStatus.Cancelled       => ("cancelled", null),
        _ => throw new InvalidOperationException($"Unmapped domain status {s}"),
    };

    /// <summary>(Status, ApprovalStatus) row → domain state.</summary>
    private static VisitDomainStatus MapDomainStatus(string status, string? approvalStatus) =>
        (status, approvalStatus) switch
        {
            ("scheduled", "pending-approval") => VisitDomainStatus.PendingApproval,
            ("scheduled", "auto-approved")    => VisitDomainStatus.AutoApproved,
            ("scheduled", "approved")         => VisitDomainStatus.Scheduled,
            ("scheduled", null)               => VisitDomainStatus.Scheduled,
            ("completed", _)                  => VisitDomainStatus.Completed,
            ("cancelled", _)                  => VisitDomainStatus.Cancelled,
            ("en-route", _)                   => VisitDomainStatus.Scheduled,
            ("on-site", _)                    => VisitDomainStatus.Scheduled,
            _ => VisitDomainStatus.Unknown,
        };
}
