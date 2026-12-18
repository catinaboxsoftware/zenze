using System;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
using System.Threading;
using System.Threading.Tasks;
using Zenze.Ado;
using Zenze.Queries.Dialects;

namespace Zenze.Queries;

/// <summary>
/// A database session that also runs the queries of the query builder, building them with its SQL dialect.
/// It wraps a plain <see cref="IDbSession"/>, to which it delegates the connection, the transactions and the SQL text,
/// so a decorated session (logging, retries, ...) keeps working under it.
/// </summary>
public sealed class QuerySession : IDbSession
{
    /// <summary>
    /// Creates a query session on a session, which it disposes when disposed
    /// </summary>
    /// <param name="session">The session that runs the SQL</param>
    /// <param name="dialect">The SQL dialect of the database</param>
    public QuerySession(IDbSession session, SqlDialectBase dialect)
    {
        Session = session;
        Dialect = dialect;
    }

    /// <summary>
    /// Creates a query session on a new <see cref="DbSession"/> over a data source
    /// </summary>
    /// <param name="dataSource">The data source of the provider</param>
    /// <param name="dialect">The SQL dialect of the database</param>
    public QuerySession(DbDataSource dataSource, SqlDialectBase dialect) : this(new DbSession(dataSource), dialect)
    {
    }

    /// <summary>
    /// Gets the session that runs the SQL
    /// </summary>
    public IDbSession Session { get; }

    /// <summary>
    /// Gets the SQL dialect used to build the queries
    /// </summary>
    public SqlDialectBase Dialect { get; }

    /// <summary>
    /// Gets the database of the session, as the dialect says it
    /// </summary>
    public DatabaseProvider Provider => Dialect.Provider;

    /// <inheritdoc />
    public DbTransaction? CurrentTransaction => Session.CurrentTransaction;

    /// <inheritdoc />
    public bool InTransaction => Session.InTransaction;

    /// <inheritdoc />
    public bool PrepareCommands
    {
        get => Session.PrepareCommands;
        set => Session.PrepareCommands = value;
    }

    /// <inheritdoc />
    public Task<DbCommand> GetCommandAsync(string sql, CommandOptions? options = null, CancellationToken cancellationToken = default) => Session.GetCommandAsync(sql, options, cancellationToken);

    /// <inheritdoc />
    public Task BeginTransactionAsync(CancellationToken cancellationToken = default) => Session.BeginTransactionAsync(cancellationToken);

    /// <inheritdoc />
    public Task BeginTransactionAsync(IsolationLevel isolationLevel, CancellationToken cancellationToken = default) => Session.BeginTransactionAsync(isolationLevel, cancellationToken);

    /// <inheritdoc />
    public Task CommitTransactionAsync(CancellationToken cancellationToken = default) => Session.CommitTransactionAsync(cancellationToken);

    /// <inheritdoc />
    public Task RollbackTransactionAsync(CancellationToken cancellationToken = default) => Session.RollbackTransactionAsync(cancellationToken);

    /// <inheritdoc />
    public Task RunInTransactionAsync(Func<CancellationToken, Task> action, Func<Exception, CancellationToken, Task<bool>>? exceptionHandler = null, CancellationToken cancellationToken = default) => Session.RunInTransactionAsync(action, exceptionHandler, cancellationToken);

    /// <inheritdoc />
    public Task RunInTransactionAsync(Func<CancellationToken, Task> action, IsolationLevel isolationLevel, Func<Exception, CancellationToken, Task<bool>>? exceptionHandler = null, CancellationToken cancellationToken = default) => Session.RunInTransactionAsync(action, isolationLevel, exceptionHandler, cancellationToken);

    /// <inheritdoc />
    public Task AfterCommitAsync(Func<CancellationToken, Task> action, CancellationToken cancellationToken = default) => Session.AfterCommitAsync(action, cancellationToken);

    /// <inheritdoc />
    public Task ChangeDatabaseAsync(string database, CancellationToken cancellationToken = default) => Session.ChangeDatabaseAsync(database, cancellationToken);

    /// <inheritdoc />
    public Task<int> ExecuteAsync(string sql, CommandOptions? options = null, CancellationToken cancellationToken = default) => Session.ExecuteAsync(sql, options, cancellationToken);

    /// <inheritdoc />
    public Task<TValue?> GetScalarAsync<TValue>(string sql, CommandOptions? options = null, CancellationToken cancellationToken = default) => Session.GetScalarAsync<TValue>(sql, options, cancellationToken);

    /// <inheritdoc />
    public Task<DbCommandReader> GetReaderAsync(string sql, CommandOptions? options = null, CancellationToken cancellationToken = default) => Session.GetReaderAsync(sql, options, cancellationToken);

    /// <inheritdoc />
    public Task<List<TRow>> GetRowsAsync<TRow>(string sql, Func<DbDataReader, TRow> hydrate, CommandOptions? options = null, CancellationToken cancellationToken = default) => Session.GetRowsAsync(sql, hydrate, options, cancellationToken);

    /// <inheritdoc />
    public Task<DataSet> GetDataSetAsync(string sql, CommandOptions? options = null, CancellationToken cancellationToken = default) => Session.GetDataSetAsync(sql, options, cancellationToken);

    /// <inheritdoc />
    public Task<DataTable> GetDataTableAsync(string sql, CommandOptions? options = null, CancellationToken cancellationToken = default) => Session.GetDataTableAsync(sql, options, cancellationToken);

    /// <inheritdoc />
    public Task<DataView> GetDataViewAsync(string sql, CommandOptions? options = null, CancellationToken cancellationToken = default) => Session.GetDataViewAsync(sql, options, cancellationToken);

    /// <inheritdoc />
    public Task<DataRowView?> GetDataRowViewAsync(string sql, CommandOptions? options = null, CancellationToken cancellationToken = default) => Session.GetDataRowViewAsync(sql, options, cancellationToken);

    /// <summary>
    /// Runs a query that returns no rows (INSERT, UPDATE, DELETE, ...)
    /// </summary>
    /// <param name="query">The query, built with the dialect of the session</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <returns>The number of rows affected</returns>
    public Task<int> ExecuteAsync(IQuery query, CancellationToken cancellationToken = default)
    {
        (string sql, Dictionary<string, object?> parameters) = query.GetQuery(Dialect);
        CommandOptions options = new(parameters, query.GetPrepared());

        //dove il driver somma le righe scritte dai trigger chiedo al database quelle della sola istruzione
        if (Dialect.OwnRowCountSql is { } rowCountSql && query is IChangeQuery { ChangedTable.HasTriggers: true })
        {
            return Session.GetScalarAsync<int>(sql + rowCountSql, options, cancellationToken);
        }
        return Session.ExecuteAsync(sql, options, cancellationToken);
    }

    /// <summary>
    /// Runs a query and returns the first column of the first row, converted to the given type (e.g. a COUNT)
    /// </summary>
    /// <typeparam name="TValue">The type of the value</typeparam>
    /// <param name="query">The query, built with the dialect of the session</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <returns>The value, or the default of <typeparamref name="TValue"/> when there are no rows or the value is NULL</returns>
    public Task<TValue?> GetScalarAsync<TValue>(IQuery query, CancellationToken cancellationToken = default)
    {
        (string sql, Dictionary<string, object?> parameters) = query.GetQuery(Dialect);
        return Session.GetScalarAsync<TValue>(sql, new CommandOptions(parameters, query.GetPrepared()), cancellationToken);
    }

    /// <inheritdoc />
    public bool CanBatch => Session.CanBatch;

    /// <inheritdoc />
    public Task<DbBatchReader> GetBatchReaderAsync(IReadOnlyList<(string Sql, IReadOnlyDictionary<string, object?>? Parameters)> commands, BatchOptions? options = null, CancellationToken cancellationToken = default) => Session.GetBatchReaderAsync(commands, options, cancellationToken);

    /// <summary>
    /// Runs more queries in one round trip, built with the dialect of the session, and returns the reader of their results in order; disposing the result closes both the reader and the batch
    /// </summary>
    /// <param name="queries">The queries</param>
    /// <param name="options">The choices of the whole batch, such as its preparation, or null for those of the session: the batch is one command, so the choices of its queries do not count</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <returns>The reader with its batch</returns>
    /// <exception cref="NotSupportedException">Thrown when the driver does not support batches (<see cref="CanBatch"/> is false)</exception>
    public Task<DbBatchReader> GetBatchReaderAsync(IReadOnlyList<IQuery> queries, BatchOptions? options = null, CancellationToken cancellationToken = default)
    {
        List<(string Sql, IReadOnlyDictionary<string, object?>? Parameters)> commands = [];
        foreach (IQuery query in queries)
        {
            (string sql, Dictionary<string, object?> parameters) = query.GetQuery(Dialect);
            commands.Add((sql, parameters));
        }
        return Session.GetBatchReaderAsync(commands, options, cancellationToken);
    }

    /// <summary>
    /// Runs a query and returns its reader; disposing the result closes both the reader and its command
    /// </summary>
    /// <param name="query">The query, built with the dialect of the session</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <returns>The reader with its command</returns>
    public Task<DbCommandReader> GetReaderAsync(IQuery query, CancellationToken cancellationToken = default)
    {
        (string sql, Dictionary<string, object?> parameters) = query.GetQuery(Dialect);
        return Session.GetReaderAsync(sql, new CommandOptions(parameters, query.GetPrepared()), cancellationToken);
    }

    /// <summary>
    /// Runs a query and reads all its rows with a function written by the caller
    /// </summary>
    /// <typeparam name="TRow">The type of the objects read</typeparam>
    /// <param name="query">The query, built with the dialect of the session</param>
    /// <param name="hydrate">Creates an object from the current row of the reader</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <returns>The rows read, in order</returns>
    public Task<List<TRow>> GetRowsAsync<TRow>(IQuery query, Func<DbDataReader, TRow> hydrate, CancellationToken cancellationToken = default)
    {
        (string sql, Dictionary<string, object?> parameters) = query.GetQuery(Dialect);
        return Session.GetRowsAsync(sql, hydrate, new CommandOptions(parameters, query.GetPrepared()), cancellationToken);
    }

    /// <summary>
    /// Runs a query and loads every result into a table of a data set
    /// </summary>
    /// <param name="query">The query, built with the dialect of the session</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <returns>The data set</returns>
    public Task<DataSet> GetDataSetAsync(IQuery query, CancellationToken cancellationToken = default)
    {
        (string sql, Dictionary<string, object?> parameters) = query.GetQuery(Dialect);
        return Session.GetDataSetAsync(sql, new CommandOptions(parameters, query.GetPrepared()), cancellationToken);
    }

    /// <summary>
    /// Runs a query and loads its first result into a data table
    /// </summary>
    /// <param name="query">The query, built with the dialect of the session</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <returns>The data table</returns>
    public Task<DataTable> GetDataTableAsync(IQuery query, CancellationToken cancellationToken = default)
    {
        (string sql, Dictionary<string, object?> parameters) = query.GetQuery(Dialect);
        return Session.GetDataTableAsync(sql, new CommandOptions(parameters, query.GetPrepared()), cancellationToken);
    }

    /// <summary>
    /// Runs a query and returns a view of its first result
    /// </summary>
    /// <param name="query">The query, built with the dialect of the session</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <returns>The data view</returns>
    public Task<DataView> GetDataViewAsync(IQuery query, CancellationToken cancellationToken = default)
    {
        (string sql, Dictionary<string, object?> parameters) = query.GetQuery(Dialect);
        return Session.GetDataViewAsync(sql, new CommandOptions(parameters, query.GetPrepared()), cancellationToken);
    }

    /// <summary>
    /// Runs a query and returns the first row of its first result
    /// </summary>
    /// <param name="query">The query, built with the dialect of the session</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <returns>The first row, or null when there are no rows</returns>
    public Task<DataRowView?> GetDataRowViewAsync(IQuery query, CancellationToken cancellationToken = default)
    {
        (string sql, Dictionary<string, object?> parameters) = query.GetQuery(Dialect);
        return Session.GetDataRowViewAsync(sql, new CommandOptions(parameters, query.GetPrepared()), cancellationToken);
    }

    /// <summary>
    /// Disposes the wrapped session
    /// </summary>
    public ValueTask DisposeAsync() => Session.DisposeAsync();

    /// <summary>
    /// Disposes the wrapped session synchronously
    /// </summary>
    public void Dispose() => Session.Dispose();
}
