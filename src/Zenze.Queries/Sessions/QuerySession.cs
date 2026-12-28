using System;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
using System.Threading;
using System.Threading.Tasks;
using Zenze.Ado;
using Zenze.Queries.Dialects;
using Zenze.Queries.Statements;

namespace Zenze.Queries.Sessions;

/// <summary>
/// Represents a database session that also runs the queries of the query builder, building them with its SQL dialect.
/// It wraps a plain <see cref="IDbSession"/>, to which it delegates the connection, the transactions and the SQL text,
/// so a decorated session (logging, retries, ...) keeps working under it.
/// </summary>
public sealed class QuerySession : DbSessionDecoratorBase
{
    /// <summary>
    /// Creates a query session on a session, which it disposes when disposed
    /// </summary>
    /// <param name="session">The session that runs the SQL</param>
    /// <param name="dialect">The SQL dialect of the database</param>
    public QuerySession(IDbSession session, SqlDialectBase dialect) : base(session)
    {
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
    /// Holds the wait for a lock set on the transaction in progress, with the statement that puts it back when the transaction is over (null when the database does it by itself), or null when none was set
    /// </summary>
    private (uint Milliseconds, string? RestoreSql)? _lockWait;

    /// <summary>
    /// Gets the SQL dialect used to build the queries
    /// </summary>
    public SqlDialectBase Dialect { get; }

    /// <summary>
    /// Gets the database of the session, as the dialect says it
    /// </summary>
    public DatabaseProvider Provider => Dialect.Provider;

    /// <summary>
    /// Runs a query that returns no rows (INSERT, UPDATE, DELETE, ...)
    /// </summary>
    /// <param name="query">The query, built with the dialect of the session</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <returns>The number of rows affected</returns>
    public Task<int> ExecuteAsync(IQuery query, CancellationToken cancellationToken = default)
    {
        (string sql, Dictionary<string, object?> parameters) = query.GetQuery(Dialect);
        CommandOptions options = new() { Parameters = parameters, Prepare = query.GetPrepared() };

        //dove il driver somma le righe scritte dai trigger chiedo al database quelle della sola istruzione
        if (Dialect.OwnRowCountSql is { } rowCountSql && query is IChangeQuery { ChangedTable: { } changedTable } && changedTable.GetHasTriggers()) return Session.GetScalarAsync<int>(sql + rowCountSql, options, cancellationToken);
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
        return Session.GetScalarAsync<TValue>(sql, new CommandOptions { Parameters = parameters, Prepare = query.GetPrepared() }, cancellationToken);
    }

    /// <summary>
    /// Runs more queries in one round trip, built with the dialect of the session, and returns the reader of their results in order; disposing the result closes both the reader and the batch
    /// </summary>
    /// <param name="queries">The queries</param>
    /// <param name="options">The choices of the whole batch, such as its preparation, or null for those of the session: the batch is one command, so the choices of its queries do not count</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <returns>The reader with its batch</returns>
    /// <exception cref="NotSupportedException">Thrown when the driver does not support batches (<see cref="IDbSession.CanBatch"/> is false)</exception>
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
        return Session.GetReaderAsync(sql, new CommandOptions { Parameters = parameters, Prepare = query.GetPrepared() }, cancellationToken);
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
        return Session.GetRowsAsync(sql, hydrate, new CommandOptions { Parameters = parameters, Prepare = query.GetPrepared() }, cancellationToken);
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
        return Session.GetDataSetAsync(sql, new CommandOptions { Parameters = parameters, Prepare = query.GetPrepared() }, cancellationToken);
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
        return Session.GetDataTableAsync(sql, new CommandOptions { Parameters = parameters, Prepare = query.GetPrepared() }, cancellationToken);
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
        return Session.GetDataViewAsync(sql, new CommandOptions { Parameters = parameters, Prepare = query.GetPrepared() }, cancellationToken);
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
        return Session.GetDataRowViewAsync(sql, new CommandOptions { Parameters = parameters, Prepare = query.GetPrepared() }, cancellationToken);
    }

    /// <inheritdoc />
    /// <remarks>With <see cref="TransactionOptions.LockWaitTimeoutMs"/> it sets the wait for a lock of the dialect on the transaction, put back when the transaction is over</remarks>
    /// <exception cref="NotSupportedException">Thrown when the database cannot set the wait for a lock</exception>
    public override async Task BeginTransactionAsync(TransactionOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);

        //un'attesa rimasta da una transazione persa, per una connessione caduta, non vale per la successiva
        if (!Session.InTransaction) await RestoreLockWaitAsync();
        if (options.LockWaitTimeoutMs is not { } milliseconds)
        {
            await Session.BeginTransactionAsync(options, cancellationToken);
            return;
        }

        //chiedo l'istruzione prima di aprire la transazione, così un database che non l'ha non lascia niente di aperto
        string setSql = Dialect.GetLockWaitTimeoutSql(milliseconds);
        await Session.BeginTransactionAsync(options with { LockWaitTimeoutMs = null }, cancellationToken);
        try
        {
            await Session.ExecuteAsync(setSql, cancellationToken: cancellationToken);
        }
        catch
        {
            try
            {
                await Session.RollbackTransactionAsync(CancellationToken.None);
            }
            catch (Exception)
            {
                //ignoro: l'errore da riportare è quello dell'istruzione
            }
            throw;
        }
        _lockWait = (milliseconds, Dialect.GetLockWaitTimeoutRestoreSql());
    }

    /// <inheritdoc />
    /// <remarks>It puts back the wait for a lock set when the transaction began, once the transaction is over</remarks>
    public override async Task CommitTransactionAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            await Session.CommitTransactionAsync(cancellationToken);
        }
        finally
        {
            //un commit rifiutato lascia la transazione aperta: rimetto l'attesa solo quando è finita
            if (!Session.InTransaction) await RestoreLockWaitAsync();
        }
    }

    /// <inheritdoc />
    /// <remarks>It puts back the wait for a lock set when the transaction began</remarks>
    public override async Task RollbackTransactionAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            await Session.RollbackTransactionAsync(cancellationToken);
        }
        finally
        {
            if (!Session.InTransaction) await RestoreLockWaitAsync();
        }
    }

    /// <inheritdoc />
    /// <remarks>
    /// With <see cref="TransactionOptions.LockWaitTimeoutMs"/> it sets the wait for a lock of the dialect on the transaction it begins and puts it back when the transaction is over, also when it fails.
    /// The wait of a transaction in progress cannot be changed: the action joins it only if this session began it with the same wait, otherwise it throws
    /// </remarks>
    /// <exception cref="NotSupportedException">Thrown when the database cannot set the wait for a lock</exception>
    /// <exception cref="InvalidOperationException">Thrown when a transaction is open and was not begun by this session with the same wait for a lock, or the session cannot begin one</exception>
    public override async Task RunInTransactionAsync(Func<CancellationToken, Task> action, TransactionOptions options, Func<Exception, CancellationToken, Task<bool>>? exceptionHandler = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (!Session.InTransaction) await RestoreLockWaitAsync();
        if (options.LockWaitTimeoutMs is not { } milliseconds)
        {
            await Session.RunInTransactionAsync(action, options, exceptionHandler, cancellationToken);
            return;
        }
        string setSql = Dialect.GetLockWaitTimeoutSql(milliseconds);
        TransactionOptions sessionOptions = options with { LockWaitTimeoutMs = null };

        //in una transazione aperta mi unisco solo se l'ho aperta io con la stessa attesa, che non si può cambiare
        if (Session.InTransaction)
        {
            if (_lockWait is not { } open || open.Milliseconds != milliseconds) throw new InvalidOperationException("The open transaction was not begun by this session with this wait for a lock, and cannot change it: ask for the wait where the transaction begins");
            await Session.RunInTransactionAsync(action, sessionOptions, exceptionHandler, cancellationToken);
            return;
        }
        try
        {
            await Session.RunInTransactionAsync(async ct =>
            {
                //la sessione di una transazione del chiamante non ne apre una, e l'attesa senza transazione resterebbe sulla connessione
                if (!Session.InTransaction) throw new InvalidOperationException("The session cannot begin a transaction, which the wait for a lock needs");
                await Session.ExecuteAsync(setSql, cancellationToken: ct);
                _lockWait = (milliseconds, Dialect.GetLockWaitTimeoutRestoreSql());
                await action(ct);
            }, sessionOptions, exceptionHandler, cancellationToken);
        }
        finally
        {
            await RestoreLockWaitAsync();
        }
    }

    /// <inheritdoc />
    /// <remarks>A transaction begun with a wait for a lock and left open is rolled back, and the wait put back, before the session is disposed</remarks>
    public override async ValueTask DisposeAsync()
    {
        if (_lockWait != null)
        {
            try
            {
                await RollbackTransactionAsync();
            }
            catch (Exception)
            {
                //ignoro: la sessione viene chiusa comunque
            }
        }
        await base.DisposeAsync();
    }

    /// <summary>
    /// Puts back the wait for a lock set on the transaction that is over, on the connection of the session; an error is ignored, since a broken connection is not reused
    /// </summary>
    private async Task RestoreLockWaitAsync()
    {
        if (_lockWait is not { } lockWait) return;
        _lockWait = null;
        if (lockWait.RestoreSql == null) return;
        try
        {
            await Session.ExecuteAsync(lockWait.RestoreSql, cancellationToken: CancellationToken.None);
        }
        catch (Exception)
        {
            //ignoro: se la connessione è caduta il pool la scarta, e l'errore da riportare è un altro
        }
    }
}
