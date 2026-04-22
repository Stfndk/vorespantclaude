using System.Data;

namespace Vorespant.Application.Visits.Ports;

/// <summary>
/// Opens a single SQL connection + transaction that handlers use to commit
/// the aggregate write and the outbox event atomically. Thin wrapper around
/// <c>ISqlConnectionFactory</c> — kept in this namespace so the Application
/// layer never leans on the shared Data package directly.
/// </summary>
public interface IUnitOfWork
{
    /// <summary>Open a new connection + transaction. The caller owns disposal.</summary>
    Task<IUnitOfWorkScope> BeginAsync(CancellationToken ct = default);
}

/// <summary>
/// A single open transaction. Dispose to roll back if <see cref="CommitAsync"/>
/// was never called.
/// </summary>
public interface IUnitOfWorkScope : IAsyncDisposable
{
    IDbConnection Connection { get; }
    IDbTransaction Transaction { get; }
    Task CommitAsync(CancellationToken ct = default);
}
