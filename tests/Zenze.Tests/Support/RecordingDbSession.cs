using System;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
using System.Threading;
using System.Threading.Tasks;
using Zenze.Ado;

namespace Zenze.Tests.Support;

/// <summary>
/// Represents an in-memory session that records the SQL it receives, without a database: commands return one affected row, reads no rows and scalars their default.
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
    /// Gets the wait for a lock of each transaction begun with options and of each action run in a transaction with options, in order: null when the options give none
    /// </summary>
    public List<uint?> LockWaits { get; } = [];

    /// <summary>
    /// Gets or sets whether <c>RunInTransactionAsync</c> opens a transaction: when false it runs the action without one, as a session on the connection and the transaction of a caller does
    /// </summary>
    public bool CanBeginTransactions { get; set; } = true;

    /// <summary>
    /// Holds whether a transaction is open: begun by <see cref="BeginTransactionAsync(TransactionOptions, CancellationToken)"/> and not ended, or the one an action runs in
    /// </summary>
    private bool _isInTransaction;

    /// <summary>
    /// Gets how many times an action was run in a transaction of its own, with or without options
    /// </summary>
    public int TransactionCount { get; private set; }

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
    public bool InTransaction => _isInTransaction;

    /// <inheritdoc />
    public bool PrepareCommands { get; set; }

    /// <inheritdoc />
    public Task<DbCommand> GetCommandAsync(string sql, CommandOptions? options = null, CancellationToken cancellationToken = default) => throw new NotSupportedException("The recording session has no connection");

    /// <inheritdoc />
    public Task BeginTransactionAsync(CancellationToken cancellationToken = default)
    {
        _isInTransaction = true;
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task BeginTransactionAsync(TransactionOptions options, CancellationToken cancellationToken = default)
    {
        IsolationLevels.Add(options.IsolationLevel);
        LockWaits.Add(options.LockWaitTimeoutMs);
        _isInTransaction = true;
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task CommitTransactionAsync(CancellationToken cancellationToken = default)
    {
        _isInTransaction = false;
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task RollbackTransactionAsync(CancellationToken cancellationToken = default)
    {
        _isInTransaction = false;
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public async Task RunInTransactionAsync(Func<CancellationToken, Task> action, Func<Exception, CancellationToken, Task<bool>>? exceptionHandler = null, CancellationToken cancellationToken = default)
    {
        TransactionCount++;
        bool isOpened = !_isInTransaction && CanBeginTransactions;
        if (isOpened) _isInTransaction = true;
        try
        {
            await action(cancellationToken);
        }
        finally
        {
            if (isOpened) _isInTransaction = false;
        }
    }

    /// <inheritdoc />
    public async Task RunInTransactionAsync(Func<CancellationToken, Task> action, TransactionOptions options, Func<Exception, CancellationToken, Task<bool>>? exceptionHandler = null, CancellationToken cancellationToken = default)
    {
        TransactionCount++;
        IsolationLevels.Add(options.IsolationLevel);
        LockWaits.Add(options.LockWaitTimeoutMs);
        bool isOpened = !_isInTransaction && CanBeginTransactions;
        if (isOpened) _isInTransaction = true;
        try
        {
            await action(cancellationToken);
        }
        finally
        {
            if (isOpened) _isInTransaction = false;
        }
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
