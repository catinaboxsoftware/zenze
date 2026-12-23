using System;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
using System.Threading;
using System.Threading.Tasks;

namespace Zenze.Ado;

/// <summary>
/// Represents a session on a database: one connection, opened at the first command, and an optional transaction shared by all the commands,
/// so that more operations can work in the same unit of work. It runs SQL text with parameters and does not depend on any query builder.
/// It is an interface because the session is where other uses plug in without changing the callers:
/// decorators that log SQL, parameters and duration, retry transient errors or route reads to a replica, or a different kind of access.
/// A decorator derives from <see cref="DbSessionDecoratorBase"/>, so that the members added to this interface later do not change it.
/// </summary>
public interface IDbSession : IAsyncDisposable, IDisposable
{
    /// <summary>
    /// Gets or sets whether the commands are prepared on the server before they run, where the call does not choose with its prepare argument; false by default
    /// </summary>
    bool PrepareCommands { get; set; }

    /// <summary>
    /// Gets the current transaction, or null
    /// </summary>
    DbTransaction? CurrentTransaction { get; }

    /// <summary>
    /// Gets whether the session is inside a transaction
    /// </summary>
    bool InTransaction { get; }

    /// <summary>
    /// Creates a command on the connection of the session, in its current transaction, opening the connection if needed; the caller disposes it
    /// </summary>
    /// <param name="sql">The SQL text</param>
    /// <param name="options">The parameters of the command and whether to prepare it, or null for no parameters and the choice of the session</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <returns>The command</returns>
    Task<DbCommand> GetCommandAsync(string sql, CommandOptions? options = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Starts a transaction
    /// </summary>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <exception cref="InvalidOperationException">Thrown when a transaction is already open, or when the transactions belong to the caller of an external connection</exception>
    Task BeginTransactionAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Starts a transaction with options, such as its isolation level, which the driver may refuse
    /// </summary>
    /// <param name="options">The options of the transaction</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <exception cref="InvalidOperationException">Thrown when a transaction is already open, or when the transactions belong to the caller of an external connection</exception>
    Task BeginTransactionAsync(TransactionOptions options, CancellationToken cancellationToken = default);

    /// <summary>
    /// Commits the current transaction
    /// </summary>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <exception cref="InvalidOperationException">Thrown when no transaction is open</exception>
    Task CommitTransactionAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Rolls back the current transaction
    /// </summary>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <exception cref="InvalidOperationException">Thrown when no transaction is open</exception>
    Task RollbackTransactionAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Runs an action in a transaction: if the session is already in a transaction the action joins it, and commit and rollback are left to whoever opened it;
    /// otherwise a transaction is opened, committed when the action ends and rolled back if it throws.
    /// On a session over a connection and a transaction of the caller, the transactions belong to the caller: the action runs in that transaction.
    /// </summary>
    /// <param name="action">The action to run</param>
    /// <param name="exceptionHandler">Called with the exception of the action, or of an action run before the commit (<see cref="BeforeCommitAsync"/>), after the rollback when this call opened the transaction, also when it joined another one; returns true to rethrow it, false to absorb it. Null to always rethrow. An error of the commit, or of an action run after it (<see cref="AfterCommitAsync"/>), is not given to the handler: it reaches the caller.</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    Task RunInTransactionAsync(Func<CancellationToken, Task> action, Func<Exception, CancellationToken, Task<bool>>? exceptionHandler = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Runs an action in a transaction with options: without a transaction it opens one with them, commits it when the action ends and rolls it back if the action throws.
    /// If the session is already in a transaction the action joins it only when its isolation level is the one asked, since the level of an open transaction cannot change;
    /// of a transaction opened by others the level is the one its driver tells. An action with <see cref="IsolationLevel.Unspecified"/> joins any transaction.
    /// </summary>
    /// <param name="action">The action to run</param>
    /// <param name="options">The options of the transaction</param>
    /// <param name="exceptionHandler">Called with the exception of the action, or of an action run before the commit (<see cref="BeforeCommitAsync"/>), after the rollback when this call opened the transaction, also when it joined another one; returns true to rethrow it, false to absorb it. Null to always rethrow</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <exception cref="InvalidOperationException">Thrown, before the action runs, when the open transaction has another level or was opened without one, or when the transaction of the caller is already over</exception>
    Task RunInTransactionAsync(Func<CancellationToken, Task> action, TransactionOptions options, Func<Exception, CancellationToken, Task<bool>>? exceptionHandler = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Runs an action inside the transaction, just before its commit: for the work that must be part of the same commit, e.g. rows collected by a hook and written together, or a check that refuses the commit.
    /// The actions run in order when the transaction opened by the session is committed, also those added while they run, until none is left; one action that throws stops the others, nothing is committed
    /// and the actions after the commit are dropped. <c>RunInTransactionAsync</c> then rolls the transaction back; after <see cref="CommitTransactionAsync"/> the transaction stays open and can only be rolled back. An action cannot begin, commit or roll back the transaction.
    /// A rollback drops the actions; without a transaction the action runs at once.
    /// </summary>
    /// <param name="action">The action to run before the commit</param>
    /// <param name="cancellationToken">Cancels the action when it runs at once</param>
    /// <exception cref="InvalidOperationException">Thrown when the session is in a transaction of an external connection, whose commit belongs to the caller</exception>
    Task BeforeCommitAsync(Func<CancellationToken, Task> action, CancellationToken cancellationToken = default);

    /// <summary>
    /// Runs an action once the data written so far is committed: in a transaction the action waits for its commit (also of an outer transaction joined by
    /// <c>RunInTransactionAsync</c>) and is dropped by a rollback; without a transaction it runs at once. For the work that must not see data that may be
    /// rolled back, e.g. a message to another system, a cache to clear or a log written elsewhere. The actions run in order after the commit, all of them even when one fails;
    /// the error of a failed action is thrown by the commit, whose data stays committed.
    /// </summary>
    /// <param name="action">The action to run after the commit</param>
    /// <param name="cancellationToken">Cancels the action when it runs at once</param>
    /// <exception cref="InvalidOperationException">Thrown when the session is in a transaction of an external connection, whose commit belongs to the caller</exception>
    Task AfterCommitAsync(Func<CancellationToken, Task> action, CancellationToken cancellationToken = default);

    /// <summary>
    /// Runs an action after the rollback of the transaction: for the work that the database cannot undo, e.g. a file already written, or state collected in memory for the commit.
    /// The actions run in order after <see cref="RollbackTransactionAsync"/>, also the one of <c>RunInTransactionAsync</c> after an error, and when the connection breaks during the transaction;
    /// all of them run even when one fails, and their errors are thrown by the rollback, but <c>RunInTransactionAsync</c> ignores them to keep the error that caused the rollback.
    /// A commit drops them, also a failed one, even when the database refused it, since the session cannot always tell whether the data was committed;
    /// so does a session disposed with its transaction still open. An action after the rollback cannot begin a transaction, also implicitly (<c>RunInTransactionAsync</c>, <c>InsertManyAsync</c>, the writes of a crudder with hooks).
    /// Without a transaction there is nothing to roll back, and the action never runs.
    /// </summary>
    /// <param name="action">The action to run after the rollback</param>
    /// <param name="cancellationToken">Kept for the same form as <see cref="AfterCommitAsync"/>; the action receives the token of the rollback</param>
    /// <returns>The task</returns>
    /// <exception cref="InvalidOperationException">Thrown when the session is in a transaction of an external connection, whose rollback belongs to the caller</exception>
    Task AfterRollbackAsync(Func<CancellationToken, Task> action, CancellationToken cancellationToken = default);

    /// <summary>
    /// Changes the current database of the connection
    /// </summary>
    /// <param name="database">The database name</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <exception cref="InvalidOperationException">Thrown when the connection belongs to the caller</exception>
    Task ChangeDatabaseAsync(string database, CancellationToken cancellationToken = default);

    /// <summary>
    /// Runs SQL that returns no rows (INSERT, UPDATE, DELETE, DDL, ...)
    /// </summary>
    /// <param name="sql">The SQL text</param>
    /// <param name="options">The parameters of the command and whether to prepare it, or null for no parameters and the choice of the session</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <returns>The number of rows affected</returns>
    Task<int> ExecuteAsync(string sql, CommandOptions? options = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Runs SQL and returns the first column of the first row, converted to the given type (e.g. a COUNT); use <see cref="object"/> for the raw value
    /// </summary>
    /// <typeparam name="TValue">The type of the value</typeparam>
    /// <param name="sql">The SQL text</param>
    /// <param name="options">The parameters of the command and whether to prepare it, or null for no parameters and the choice of the session</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <returns>The value, or the default of <typeparamref name="TValue"/> when there are no rows or the value is NULL</returns>
    Task<TValue?> GetScalarAsync<TValue>(string sql, CommandOptions? options = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Runs SQL and returns its reader, to read the rows directly; disposing the result closes both the reader and its command
    /// </summary>
    /// <param name="sql">The SQL text</param>
    /// <param name="options">The parameters of the command and whether to prepare it, or null for no parameters and the choice of the session</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <returns>The reader with its command</returns>
    Task<DbCommandReader> GetReaderAsync(string sql, CommandOptions? options = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets whether the driver runs more commands in one round trip with a batch (see <see cref="GetBatchReaderAsync"/>), as MySqlConnector and Npgsql do
    /// </summary>
    bool CanBatch { get; }

    /// <summary>
    /// Runs more SQL commands in one round trip, in the current transaction, and returns the reader of their results in order;
    /// disposing the result closes both the reader and the batch
    /// </summary>
    /// <param name="commands">The SQL texts with their parameters, or null for none</param>
    /// <param name="options">The choices of the whole batch, such as its preparation, or null for those of the session: the batch is one command, so the choices of its queries do not count</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <returns>The reader with its batch</returns>
    /// <exception cref="NotSupportedException">Thrown when the driver does not support batches (<see cref="CanBatch"/> is false)</exception>
    Task<DbBatchReader> GetBatchReaderAsync(IReadOnlyList<(string Sql, IReadOnlyDictionary<string, object?>? Parameters)> commands, BatchOptions? options = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Runs SQL and reads all its rows with a function written by the caller
    /// (e.g. <c>GetRowsAsync(sql, reader => new User(reader.GetInt32(0), reader.GetString(1)))</c>)
    /// </summary>
    /// <typeparam name="TRow">The type of the objects read</typeparam>
    /// <param name="sql">The SQL text</param>
    /// <param name="hydrate">Creates an object from the current row of the reader</param>
    /// <param name="options">The parameters of the command and whether to prepare it, or null for no parameters and the choice of the session</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <returns>The rows read, in order</returns>
    Task<List<TRow>> GetRowsAsync<TRow>(string sql, Func<DbDataReader, TRow> hydrate, CommandOptions? options = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Runs SQL and loads every result into a table of a data set
    /// </summary>
    /// <param name="sql">The SQL text</param>
    /// <param name="options">The parameters of the command and whether to prepare it, or null for no parameters and the choice of the session</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <returns>The data set, with one table for each result</returns>
    Task<DataSet> GetDataSetAsync(string sql, CommandOptions? options = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Runs SQL and loads its first result into a data table
    /// </summary>
    /// <param name="sql">The SQL text</param>
    /// <param name="options">The parameters of the command and whether to prepare it, or null for no parameters and the choice of the session</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <returns>The data table</returns>
    Task<DataTable> GetDataTableAsync(string sql, CommandOptions? options = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Runs SQL and returns a view of its first result
    /// </summary>
    /// <param name="sql">The SQL text</param>
    /// <param name="options">The parameters of the command and whether to prepare it, or null for no parameters and the choice of the session</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <returns>The data view</returns>
    Task<DataView> GetDataViewAsync(string sql, CommandOptions? options = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Runs SQL and returns the first row of its first result
    /// </summary>
    /// <param name="sql">The SQL text</param>
    /// <param name="options">The parameters of the command and whether to prepare it, or null for no parameters and the choice of the session</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <returns>The first row, or null when there are no rows</returns>
    Task<DataRowView?> GetDataRowViewAsync(string sql, CommandOptions? options = null, CancellationToken cancellationToken = default);
}
