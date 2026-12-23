using System;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
using System.Threading;
using System.Threading.Tasks;

namespace Zenze.Ado;

/// <summary>
/// Provides the base of a session that wraps another one to add a behaviour (logging, retries, reads routed to a replica, ...): every member passes the call to the wrapped session,
/// so a decorator overrides only the members it changes, and a member added to <see cref="IDbSession"/> later reaches the wrapped session without changing the decorator.
/// The overloads without <see cref="TransactionOptions"/> call the ones with them, so a decorator of the transactions overrides one method for each operation
/// </summary>
/// <param name="session">The session to wrap, which the decorator disposes when disposed</param>
public abstract class DbSessionDecoratorBase(IDbSession session) : IDbSession
{
    /// <summary>
    /// Gets the wrapped session
    /// </summary>
    public IDbSession Session { get; } = session;

    /// <summary>
    /// Holds the options of a transaction begun without options
    /// </summary>
    private static readonly TransactionOptions _defaultOptions = new();

    /// <inheritdoc />
    public virtual bool PrepareCommands
    {
        get => Session.PrepareCommands;
        set => Session.PrepareCommands = value;
    }

    /// <inheritdoc />
    public virtual DbTransaction? CurrentTransaction => Session.CurrentTransaction;

    /// <inheritdoc />
    public virtual bool InTransaction => Session.InTransaction;

    /// <inheritdoc />
    public virtual Task<DbCommand> GetCommandAsync(string sql, CommandOptions? options = null, CancellationToken cancellationToken = default) => Session.GetCommandAsync(sql, options, cancellationToken);

    /// <summary>
    /// Starts a transaction without options, through the overload with <see cref="TransactionOptions"/>, so that a decorator overrides that one only
    /// </summary>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <returns>The task</returns>
    public Task BeginTransactionAsync(CancellationToken cancellationToken = default) => BeginTransactionAsync(_defaultOptions, cancellationToken);

    /// <inheritdoc />
    public virtual Task BeginTransactionAsync(TransactionOptions options, CancellationToken cancellationToken = default) => Session.BeginTransactionAsync(options, cancellationToken);

    /// <inheritdoc />
    public virtual Task CommitTransactionAsync(CancellationToken cancellationToken = default) => Session.CommitTransactionAsync(cancellationToken);

    /// <inheritdoc />
    public virtual Task RollbackTransactionAsync(CancellationToken cancellationToken = default) => Session.RollbackTransactionAsync(cancellationToken);

    /// <summary>
    /// Runs an action in a transaction without options, through the overload with <see cref="TransactionOptions"/>, so that a decorator overrides that one only
    /// </summary>
    /// <param name="action">The action to run</param>
    /// <param name="exceptionHandler">Called with the exception of the action, as in the overload with options</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <returns>The task</returns>
    public Task RunInTransactionAsync(Func<CancellationToken, Task> action, Func<Exception, CancellationToken, Task<bool>>? exceptionHandler = null, CancellationToken cancellationToken = default) => RunInTransactionAsync(action, _defaultOptions, exceptionHandler, cancellationToken);

    /// <inheritdoc />
    public virtual Task RunInTransactionAsync(Func<CancellationToken, Task> action, TransactionOptions options, Func<Exception, CancellationToken, Task<bool>>? exceptionHandler = null, CancellationToken cancellationToken = default) => Session.RunInTransactionAsync(action, options, exceptionHandler, cancellationToken);

    /// <inheritdoc />
    public virtual Task BeforeCommitAsync(Func<CancellationToken, Task> action, CancellationToken cancellationToken = default) => Session.BeforeCommitAsync(action, cancellationToken);

    /// <inheritdoc />
    public virtual Task AfterRollbackAsync(Func<CancellationToken, Task> action, CancellationToken cancellationToken = default) => Session.AfterRollbackAsync(action, cancellationToken);

    /// <inheritdoc />
    public virtual Task AfterCommitAsync(Func<CancellationToken, Task> action, CancellationToken cancellationToken = default) => Session.AfterCommitAsync(action, cancellationToken);

    /// <inheritdoc />
    public virtual Task ChangeDatabaseAsync(string database, CancellationToken cancellationToken = default) => Session.ChangeDatabaseAsync(database, cancellationToken);

    /// <inheritdoc />
    public virtual Task<int> ExecuteAsync(string sql, CommandOptions? options = null, CancellationToken cancellationToken = default) => Session.ExecuteAsync(sql, options, cancellationToken);

    /// <inheritdoc />
    public virtual Task<TValue?> GetScalarAsync<TValue>(string sql, CommandOptions? options = null, CancellationToken cancellationToken = default) => Session.GetScalarAsync<TValue>(sql, options, cancellationToken);

    /// <inheritdoc />
    public virtual Task<DbCommandReader> GetReaderAsync(string sql, CommandOptions? options = null, CancellationToken cancellationToken = default) => Session.GetReaderAsync(sql, options, cancellationToken);

    /// <inheritdoc />
    public virtual Task<List<TRow>> GetRowsAsync<TRow>(string sql, Func<DbDataReader, TRow> hydrate, CommandOptions? options = null, CancellationToken cancellationToken = default) => Session.GetRowsAsync(sql, hydrate, options, cancellationToken);

    /// <inheritdoc />
    public virtual Task<DataSet> GetDataSetAsync(string sql, CommandOptions? options = null, CancellationToken cancellationToken = default) => Session.GetDataSetAsync(sql, options, cancellationToken);

    /// <inheritdoc />
    public virtual Task<DataTable> GetDataTableAsync(string sql, CommandOptions? options = null, CancellationToken cancellationToken = default) => Session.GetDataTableAsync(sql, options, cancellationToken);

    /// <inheritdoc />
    public virtual Task<DataView> GetDataViewAsync(string sql, CommandOptions? options = null, CancellationToken cancellationToken = default) => Session.GetDataViewAsync(sql, options, cancellationToken);

    /// <inheritdoc />
    public virtual Task<DataRowView?> GetDataRowViewAsync(string sql, CommandOptions? options = null, CancellationToken cancellationToken = default) => Session.GetDataRowViewAsync(sql, options, cancellationToken);

    /// <inheritdoc />
    public virtual bool CanBatch => Session.CanBatch;

    /// <inheritdoc />
    public virtual Task<DbBatchReader> GetBatchReaderAsync(IReadOnlyList<(string Sql, IReadOnlyDictionary<string, object?>? Parameters)> commands, BatchOptions? options = null, CancellationToken cancellationToken = default) => Session.GetBatchReaderAsync(commands, options, cancellationToken);

    /// <summary>
    /// Disposes the wrapped session
    /// </summary>
    /// <returns>The task</returns>
    public virtual ValueTask DisposeAsync() => Session.DisposeAsync();

    /// <summary>
    /// Disposes the wrapped session synchronously
    /// </summary>
    public virtual void Dispose() => Session.Dispose();
}
