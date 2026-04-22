using System.Data;
using Vorespant.Application.Visits.Ports;
using Vorespant.Data;

namespace Vorespant.Infrastructure.Visits;

/// <summary>
/// <see cref="IUnitOfWork"/> adapter backed by <see cref="ISqlConnectionFactory"/>.
/// Opens a connection, begins a serializable-by-default transaction, and hands
/// the caller a scope whose disposal rolls back any uncommitted work.
/// </summary>
/// <remarks>
/// Default isolation is <see cref="IsolationLevel.ReadCommitted"/> — handlers
/// that need stronger guarantees (phantom-row sensitive aggregates) open their
/// own explicit transaction. All our handlers today are fine with RC because
/// the writes are single-row and idempotent.
/// </remarks>
public sealed class UnitOfWork : IUnitOfWork
{
    private readonly ISqlConnectionFactory _connections;

    public UnitOfWork(ISqlConnectionFactory connections)
    {
        _connections = connections ?? throw new ArgumentNullException(nameof(connections));
    }

    /// <inheritdoc />
    public async Task<IUnitOfWorkScope> BeginAsync(CancellationToken ct = default)
    {
        var connection = await _connections.CreateAsync(ct).ConfigureAwait(false);
        var transaction = connection.BeginTransaction(IsolationLevel.ReadCommitted);
        return new Scope(connection, transaction);
    }

    /// <summary>
    /// A single open connection + transaction. Dispose always runs — if the
    /// caller forgot <see cref="CommitAsync"/> the underlying provider aborts
    /// the transaction on connection close.
    /// </summary>
    private sealed class Scope : IUnitOfWorkScope
    {
        private readonly IDbConnection _connection;
        private readonly IDbTransaction _transaction;
        private bool _committed;
        private bool _disposed;

        public Scope(IDbConnection connection, IDbTransaction transaction)
        {
            _connection = connection;
            _transaction = transaction;
        }

        public IDbConnection Connection => _connection;
        public IDbTransaction Transaction => _transaction;

        public Task CommitAsync(CancellationToken ct = default)
        {
            _transaction.Commit();
            _committed = true;
            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync()
        {
            if (_disposed) return ValueTask.CompletedTask;
            _disposed = true;

            try
            {
                if (!_committed)
                {
                    try { _transaction.Rollback(); }
                    catch { /* ignore — connection close rolls back anyway */ }
                }
            }
            finally
            {
                _transaction.Dispose();
                _connection.Dispose();
            }

            return ValueTask.CompletedTask;
        }
    }
}
