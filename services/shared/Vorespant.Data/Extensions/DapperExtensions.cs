using System.Data;
using Dapper;
using Polly;

namespace Vorespant.Data.Extensions;

/// <summary>
/// Small, focused helpers that wrap Dapper calls in the shared resilience
/// pipeline (<see cref="SqlRetry.Pipeline"/>) and expose them as async-first
/// methods.
/// </summary>
/// <remarks>
/// Repositories should call these helpers rather than Dapper directly. Using
/// raw <c>IDbConnection.QueryAsync</c> skips the retry pipeline and is a PR
/// smell — if you need a code path that's deliberately unretried (e.g. a
/// write inside a transaction that has already partially committed), use
/// <see cref="RawQueryAsync{T}"/> or <see cref="RawExecuteAsync"/> with an
/// explanatory comment.
/// </remarks>
public static class DapperExtensions
{
    /// <summary>
    /// Executes a parameterised SELECT with the shared transient-error retry pipeline.
    /// </summary>
    /// <typeparam name="T">Row projection type.</typeparam>
    /// <param name="connection">An open connection from <see cref="ISqlConnectionFactory"/>.</param>
    /// <param name="sql">Parameterised T-SQL. String interpolation on SQL is banned — use <paramref name="param"/>.</param>
    /// <param name="param">Anonymous object holding SqlParameter values.</param>
    /// <param name="transaction">Ambient transaction if one is active.</param>
    /// <param name="commandTimeout">Overrides the connection's default 30s timeout.</param>
    /// <param name="ct">Cancellation token.</param>
    public static async Task<IReadOnlyList<T>> QueryAsync<T>(
        this IDbConnection connection,
        string sql,
        object? param = null,
        IDbTransaction? transaction = null,
        int? commandTimeout = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentException.ThrowIfNullOrEmpty(sql);

        return await SqlRetry.Pipeline.ExecuteAsync(async token =>
        {
            var definition = new CommandDefinition(sql, param, transaction, commandTimeout, cancellationToken: token);
            var rows = await connection.QueryAsync<T>(definition).ConfigureAwait(false);
            return (IReadOnlyList<T>)rows.AsList();
        }, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Executes a parameterised SELECT expecting zero or one row, returning
    /// <see langword="default"/> when no row matches.
    /// </summary>
    public static async Task<T?> QuerySingleOrDefaultAsync<T>(
        this IDbConnection connection,
        string sql,
        object? param = null,
        IDbTransaction? transaction = null,
        int? commandTimeout = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentException.ThrowIfNullOrEmpty(sql);

        return await SqlRetry.Pipeline.ExecuteAsync(async token =>
        {
            var definition = new CommandDefinition(sql, param, transaction, commandTimeout, cancellationToken: token);
            return await connection.QuerySingleOrDefaultAsync<T>(definition).ConfigureAwait(false);
        }, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Executes a parameterised INSERT/UPDATE/DELETE with the shared retry pipeline.
    /// </summary>
    /// <remarks>
    /// Retries on transient errors are safe for idempotent writes only. An INSERT
    /// of a row with a server-generated key is idempotent as long as the statement
    /// uses NEWSEQUENTIALID / OUTPUT INSERTED and the repository treats duplicate
    /// keys as errors. If you're writing a non-idempotent command (e.g. a counter
    /// increment outside a transaction), call <see cref="RawExecuteAsync"/> instead.
    /// </remarks>
    public static async Task<int> ExecuteAsync(
        this IDbConnection connection,
        string sql,
        object? param = null,
        IDbTransaction? transaction = null,
        int? commandTimeout = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentException.ThrowIfNullOrEmpty(sql);

        return await SqlRetry.Pipeline.ExecuteAsync(async token =>
        {
            var definition = new CommandDefinition(sql, param, transaction, commandTimeout, cancellationToken: token);
            return await connection.ExecuteAsync(definition).ConfigureAwait(false);
        }, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Executes a parameterised command returning a single scalar (e.g. COUNT, aggregate).
    /// </summary>
    public static async Task<T?> ExecuteScalarAsync<T>(
        this IDbConnection connection,
        string sql,
        object? param = null,
        IDbTransaction? transaction = null,
        int? commandTimeout = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentException.ThrowIfNullOrEmpty(sql);

        return await SqlRetry.Pipeline.ExecuteAsync(async token =>
        {
            var definition = new CommandDefinition(sql, param, transaction, commandTimeout, cancellationToken: token);
            return await connection.ExecuteScalarAsync<T>(definition).ConfigureAwait(false);
        }, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Unretried Dapper query — for code paths that must not be retried.
    /// Document the reason at the call site.
    /// </summary>
    public static async Task<IReadOnlyList<T>> RawQueryAsync<T>(
        this IDbConnection connection,
        string sql,
        object? param = null,
        IDbTransaction? transaction = null,
        int? commandTimeout = null,
        CancellationToken ct = default)
    {
        var definition = new CommandDefinition(sql, param, transaction, commandTimeout, cancellationToken: ct);
        var rows = await connection.QueryAsync<T>(definition).ConfigureAwait(false);
        return rows.AsList();
    }

    /// <summary>
    /// Unretried Dapper execute — for code paths that must not be retried.
    /// Document the reason at the call site.
    /// </summary>
    public static async Task<int> RawExecuteAsync(
        this IDbConnection connection,
        string sql,
        object? param = null,
        IDbTransaction? transaction = null,
        int? commandTimeout = null,
        CancellationToken ct = default)
    {
        var definition = new CommandDefinition(sql, param, transaction, commandTimeout, cancellationToken: ct);
        return await connection.ExecuteAsync(definition).ConfigureAwait(false);
    }
}
