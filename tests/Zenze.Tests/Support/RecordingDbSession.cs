using System;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
using System.Threading;
using System.Threading.Tasks;
using Zenze.Ado;

namespace Zenze.Tests.Support;

/// <summary>
/// In-memory session that records the SQL it receives, without a database: commands return one affected row, reads no rows and scalars their default.
/// Commands and readers are not supported, since they need a real connection.
/// </summary>
public sealed class RecordingDbSession : IDbSession
{
    /// <summary>
    /// Gets the SQL received, in order
    /// </summary>
    public List<string> Sql { get; } = [];

    /// <summary>
    /// Gets whether each SQL received is prepared, by the choice of the call or of the session, in the same order as <see cref="Sql"/>
    /// </summary>
    public List<bool> PreparedSql { get; } = [];

    /// <summary>
    /// Gets whether each batch received is prepared, by the choice of the call or of the session, in order
    /// </summary>
    public List<bool> PreparedBatches { get; } = [];

    /// <summary>
    /// Gets the isolation level of each transaction begun with options and of each action run in a transaction with options, in order
    /// </summary>
    public List<IsolationLevel> IsolationLevels { get; } = [];

    /// <summary>
    /// Gets how many actions were registered to run before the commit
    /// </summary>
    public int BeforeCommitCount { get; private set; }

    /// <summary>
    /// Gets how many actions were registered to run after a rollback
    /// </summary>
    public int AfterRollbackCount { get; private set; }

    /// <inheritdoc />
    public DbTransaction? CurrentTransaction => null;

    /// <inheritdoc />
    public bool InTransaction => false;

    /// <inheritdoc />
    public bool PrepareCommands { get; set; }

    /// <inheritdoc />
    public Task<DbCommand> GetCommandAsync(string sql, CommandOptions? options = null, CancellationToken cancellationToken = default) => throw new NotSupportedException("The recording session has no connection");

    /// <inheritdoc />
    public Task BeginTransactionAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

    /// <inheritdoc />
    public Task BeginTransactionAsync(TransactionOptions options, CancellationToken cancellationToken = default)
    {
        IsolationLevels.Add(options.IsolationLevel);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task CommitTransactionAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

    /// <inheritdoc />
    public Task RollbackTransactionAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

    /// <inheritdoc />
    public Task RunInTransactionAsync(Func<CancellationToken, Task> action, Func<Exception, CancellationToken, Task<bool>>? exceptionHandler = null, CancellationToken cancellationToken = default) => action(cancellationToken);

    /// <inheritdoc />
    public Task RunInTransactionAsync(Func<CancellationToken, Task> action, TransactionOptions options, Func<Exception, CancellationToken, Task<bool>>? exceptionHandler = null, CancellationToken cancellationToken = default)
    {
        IsolationLevels.Add(options.IsolationLevel);
        return action(cancellationToken);
    }

    /// <inheritdoc />
    public Task ChangeDatabaseAsync(string database, CancellationToken cancellationToken = default) => Task.CompletedTask;

    /// <inheritdoc />
    public Task<int> ExecuteAsync(string sql, CommandOptions? options = null, CancellationToken cancellationToken = default)
    {
        Sql.Add(sql);
        PreparedSql.Add(options?.Prepare ?? PrepareCommands);
        return Task.FromResult(1);
    }

    /// <inheritdoc />
    public Task<TValue?> GetScalarAsync<TValue>(string sql, CommandOptions? options = null, CancellationToken cancellationToken = default)
    {
        Sql.Add(sql);
        PreparedSql.Add(options?.Prepare ?? PrepareCommands);
        return Task.FromResult(default(TValue));
    }

    /// <inheritdoc />
    public bool CanBatch => false;

    /// <inheritdoc />
    public Task<DbBatchReader> GetBatchReaderAsync(IReadOnlyList<(string Sql, IReadOnlyDictionary<string, object?>? Parameters)> commands, BatchOptions? options = null, CancellationToken cancellationToken = default)
    {
        PreparedBatches.Add(options?.Prepare ?? PrepareCommands);
        throw new NotSupportedException("The recording session has no connection");
    }

    /// <inheritdoc />
    public Task<DbCommandReader> GetReaderAsync(string sql, CommandOptions? options = null, CancellationToken cancellationToken = default) => throw new NotSupportedException("The recording session has no connection");

    /// <inheritdoc />
    public Task<List<TRow>> GetRowsAsync<TRow>(string sql, Func<DbDataReader, TRow> hydrate, CommandOptions? options = null, CancellationToken cancellationToken = default)
    {
        Sql.Add(sql);
        PreparedSql.Add(options?.Prepare ?? PrepareCommands);
        return Task.FromResult(new List<TRow>());
    }

    /// <inheritdoc />
    public Task<DataSet> GetDataSetAsync(string sql, CommandOptions? options = null, CancellationToken cancellationToken = default)
    {
        Sql.Add(sql);
        PreparedSql.Add(options?.Prepare ?? PrepareCommands);
        return Task.FromResult(new DataSet());
    }

    /// <inheritdoc />
    public Task<DataTable> GetDataTableAsync(string sql, CommandOptions? options = null, CancellationToken cancellationToken = default)
    {
        Sql.Add(sql);
        PreparedSql.Add(options?.Prepare ?? PrepareCommands);
        return Task.FromResult(new DataTable());
    }

    /// <inheritdoc />
    public Task<DataView> GetDataViewAsync(string sql, CommandOptions? options = null, CancellationToken cancellationToken = default)
    {
        Sql.Add(sql);
        PreparedSql.Add(options?.Prepare ?? PrepareCommands);
        return Task.FromResult(new DataView());
    }

    /// <inheritdoc />
    public Task<DataRowView?> GetDataRowViewAsync(string sql, CommandOptions? options = null, CancellationToken cancellationToken = default)
    {
        Sql.Add(sql);
        PreparedSql.Add(options?.Prepare ?? PrepareCommands);
        return Task.FromResult<DataRowView?>(null);
    }

    /// <inheritdoc />
    public Task BeforeCommitAsync(Func<CancellationToken, Task> action, CancellationToken cancellationToken = default)
    {
        BeforeCommitCount++;
        return action(cancellationToken);
    }

    /// <inheritdoc />
    public Task AfterRollbackAsync(Func<CancellationToken, Task> action, CancellationToken cancellationToken = default)
    {
        AfterRollbackCount++;
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task AfterCommitAsync(Func<CancellationToken, Task> action, CancellationToken cancellationToken = default) => action(cancellationToken);

    /// <inheritdoc />
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    /// <inheritdoc />
    public void Dispose()
    {
    }
}
