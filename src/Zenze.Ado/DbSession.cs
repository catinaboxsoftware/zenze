using System;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
using System.Globalization;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Threading.Tasks;

namespace Zenze.Ado;

/// <summary>
/// Session on any ADO.NET provider: the driver is chosen by the application, which passes its <see cref="DbDataSource"/>
/// (e.g. MySqlConnector's MySqlDataSource) or an existing connection
/// </summary>
public sealed class DbSession : IDbSession
{
    /// <summary>
    /// Source of the connection, or null when the session works on an external connection
    /// </summary>
    private readonly DbDataSource? _dataSource;

    /// <summary>
    /// Connection of the session, created at the first command when it comes from the data source
    /// </summary>
    private DbConnection? _connection;

    /// <summary>
    /// Current transaction, or null
    /// </summary>
    private DbTransaction? _transaction;

    /// <summary>
    /// Manager of the transactions of the library that shares the connection, or null when the session owns its transactions or works in a fixed transaction of the caller
    /// </summary>
    private readonly IExternalTransactionManager? _transactionManager;

    /// <summary>
    /// Whether the transaction in progress was begun by this session through the manager, so that the session commits or rolls it back
    /// </summary>
    private bool _ownsManagedTransaction;

    /// <summary>
    /// Isolation level asked for the transaction that the session opened last: the one the driver tells can differ (e.g. SQLite turns read committed into serializable)
    /// </summary>
    private IsolationLevel _isolationLevel;

    /// <summary>
    /// The options of a transaction begun without options
    /// </summary>
    private static readonly TransactionOptions _defaultOptions = new();

    /// <summary>
    /// Whether the session owns the connection and its transactions: false when they belong to the caller (e.g. another data access library)
    /// </summary>
    private readonly bool _ownsConnection;

    /// <summary>
    /// Whether the session begins, commits and rolls back its own transactions: on its own connection, and on one of the caller without a transaction
    /// </summary>
    private readonly bool _ownsTransactions;

    /// <summary>
    /// Whether the session opened an external connection that was closed, so it closes it again when disposed
    /// </summary>
    private bool _openedExternalConnection;

    /// <summary>
    /// Whether the session has been disposed
    /// </summary>
    private bool _disposed;

    /// <summary>
    /// Gets or sets whether a loop is reading rows one at a time on the connection, which is busy until it ends
    /// </summary>
    internal bool IsStreaming { get; set; }

    /// <summary>
    /// The actions to run inside the current transaction before its commit, in order
    /// </summary>
    private readonly List<Func<CancellationToken, Task>> _beforeCommitActions = [];

    /// <summary>
    /// Whether the actions before the commit are running, so that they cannot begin, commit or roll back the transaction they are part of
    /// </summary>
    private bool _isRunningBeforeCommit;

    /// <summary>
    /// Whether the actions after the rollback are running, so that they cannot begin a transaction that the caller did not ask for
    /// </summary>
    private bool _isRunningAfterRollback;

    /// <summary>
    /// Whether an action before the commit failed, so that the open transaction can only be rolled back
    /// </summary>
    private bool _isCommitRefused;

    /// <summary>
    /// The actions to run after the commit of the current transaction, in order
    /// </summary>
    private readonly List<Func<CancellationToken, Task>> _afterCommitActions = [];

    /// <summary>
    /// The actions to run after the rollback of the current transaction, in order
    /// </summary>
    private readonly List<Func<CancellationToken, Task>> _afterRollbackActions = [];

    /// <summary>
    /// Creates a session that opens its own connection from a data source, at the first command, and closes it when disposed
    /// </summary>
    /// <param name="dataSource">The data source of the provider</param>
    public DbSession(DbDataSource dataSource)
    {
        _dataSource = dataSource;
        _ownsConnection = true;
        _ownsTransactions = true;
    }

    /// <summary>
    /// Creates a session on an existing connection of the caller, and on its transaction if it has one.
    /// With a transaction, the session joins it and does not commit or roll it back, since it belongs to the caller, and <c>RunInTransactionAsync</c> runs the action in it.
    /// Without one, the session begins, commits and rolls back its own transactions on the connection, as on a connection of its own, so that a write of more commands is atomic.
    /// If the connection is closed the session opens it, and closes it again when disposed; otherwise it leaves the connection to the caller.
    /// </summary>
    /// <param name="connection">The connection</param>
    /// <param name="transaction">The transaction open on the connection, or null (the default) when there is none</param>
    public DbSession(DbConnection connection, DbTransaction? transaction = null)
    {
        _connection = connection;
        _transaction = transaction;
        _ownsConnection = false;
        _ownsTransactions = transaction == null;
    }

    /// <summary>
    /// Creates a session on an existing connection shared with another data access library, whose transactions are managed by <paramref name="transactionManager"/>:
    /// the session joins the transaction in progress, asking for it at every command, and when there is none <c>RunInTransactionAsync</c> and <c>BeginTransactionAsync</c> begin one through the manager,
    /// so that a write of more commands is atomic also outside the transactions of the other library. A transaction begun by the library belongs to it: the session never commits nor rolls it back
    /// </summary>
    /// <param name="connection">The shared connection</param>
    /// <param name="transactionManager">The manager of the transactions of the library</param>
    public DbSession(DbConnection connection, IExternalTransactionManager transactionManager)
    {
        ArgumentNullException.ThrowIfNull(transactionManager);
        _connection = connection;
        _transactionManager = transactionManager;
        _ownsConnection = false;
    }

    /// <summary>
    /// Gets whether the session owns the transaction in progress, so that it commits or rolls it back: always on its own connection and on one of the caller without a transaction, and on a shared one only the transaction it began through the manager
    /// </summary>
    private bool OwnsCurrentTransaction => _ownsTransactions || _ownsManagedTransaction;

    /// <inheritdoc />
    public DbTransaction? CurrentTransaction
    {
        get
        {
            DbTransaction? transaction = _transactionManager != null ? _transactionManager.Current : _transaction;
            return transaction?.Connection != null ? transaction : null;
        }
    }

    /// <inheritdoc />
    public bool InTransaction => CurrentTransaction != null;

    /// <inheritdoc />
    public bool PrepareCommands { get; set; }

    /// <inheritdoc />
    public async Task<DbCommand> GetCommandAsync(string sql, CommandOptions? options = null, CancellationToken cancellationToken = default)
    {
        DbConnection connection = await OpenConnectionAsync(cancellationToken);
        DbCommand command = connection.CreateCommand();
        try
        {
            command.CommandText = sql;

            //non passo una transazione esterna che il chiamante ha già concluso, riconoscibile dalla connessione azzerata
            command.Transaction = CurrentTransaction;

            //creo i parametri con le API comuni a tutti i driver; NULL diventa DBNull
            if (options?.Parameters is { } parameters)
            {
                foreach ((string name, object? value) in parameters)
                {
                    command.Parameters.Add(SetParameter(command.CreateParameter(), name, value));
                }
            }

            //preparo il comando sul server solo se richiesto, perché costa un giro in più e conviene solo se il comando si ripete sulla stessa connessione
            if (options?.Prepare ?? PrepareCommands)
            {
                await command.PrepareAsync(cancellationToken);
            }
            return command;
        }
        catch
        {
            //chiudo il comando se la preparazione fallisce, perché il chiamante non lo riceve
            await command.DisposeAsync();
            throw;
        }
    }

    /// <inheritdoc />
    /// <remarks>Creates the connection of the session, without opening it, to ask the driver</remarks>
    public bool CanBatch => !_disposed && ((_connection ??= _dataSource?.CreateConnection())?.CanCreateBatch ?? false);

    /// <inheritdoc />
    public async Task<DbBatchReader> GetBatchReaderAsync(IReadOnlyList<(string Sql, IReadOnlyDictionary<string, object?>? Parameters)> commands, BatchOptions? options = null, CancellationToken cancellationToken = default)
    {
        if (!CanBatch) throw new NotSupportedException("The driver does not support batches: run the commands one at a time");
        DbConnection connection = await OpenConnectionAsync(cancellationToken);
        DbBatch batch = connection.CreateBatch();
        try
        {
            //aggiungo i comandi con i loro parametri, nella transazione corrente
            batch.Transaction = CurrentTransaction;
            foreach ((string sql, IReadOnlyDictionary<string, object?>? parameters) in commands)
            {
                DbBatchCommand command = batch.CreateBatchCommand();
                command.CommandText = sql;
                foreach ((string name, object? value) in parameters ?? new Dictionary<string, object?>())
                {
                    command.Parameters.Add(SetParameter(command.CreateParameter(), name, value));
                }
                batch.BatchCommands.Add(command);
            }
            if (options?.Prepare ?? PrepareCommands)
            {
                await batch.PrepareAsync(cancellationToken);
            }
            return new DbBatchReader(batch, await batch.ExecuteReaderAsync(cancellationToken));
        }
        catch
        {
            //chiudo il batch se l'esecuzione fallisce, perché il chiamante non lo riceve
            await batch.DisposeAsync();
            throw;
        }
    }

    /// <inheritdoc />
    public Task BeginTransactionAsync(CancellationToken cancellationToken = default) => BeginTransactionAsync(_defaultOptions, cancellationToken);

    /// <inheritdoc />
    public async Task BeginTransactionAsync(TransactionOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (options.LockWaitTimeoutMs != null) throw new NotSupportedException("The wait for a lock is set through a QuerySession, which knows the database");
        CheckNotRunningTransactionActions();
        CheckNotStreaming();
        if (_transactionManager != null)
        {
            if (InTransaction) throw new InvalidOperationException("A transaction is already open: commit or roll it back first, or use RunInTransactionAsync to join it");
            await _transactionManager.BeginAsync(options, cancellationToken);
            _ownsManagedTransaction = true;
            _isolationLevel = options.IsolationLevel;
            return;
        }
        if (!_ownsTransactions) throw new InvalidOperationException("The transactions of an external connection belong to the caller");
        if (_transaction != null) throw new InvalidOperationException("A transaction is already open: commit or roll it back first, or use RunInTransactionAsync to join it");
        DbConnection connection = await OpenConnectionAsync(cancellationToken);
        _transaction = await connection.BeginTransactionAsync(options.IsolationLevel, cancellationToken);
        _isolationLevel = options.IsolationLevel;
    }

    /// <inheritdoc />
    public async Task CommitTransactionAsync(CancellationToken cancellationToken = default)
    {
        //lo controllo prima di tutto, perché un commit rifiutato dal driver farebbe dimenticare alla sessione una transazione ancora aperta
        CheckNotStreaming();
        DbTransaction? transaction = _transactionManager != null ? null : GetOwnedTransaction();
        if (_transactionManager != null && !_ownsManagedTransaction) throw new InvalidOperationException("The transaction belongs to the caller, who commits it");
        CheckNotRunningTransactionActions();
        if (_isCommitRefused) throw new InvalidOperationException("An action before the commit failed: roll the transaction back");
        await RunBeforeCommitActionsAsync(cancellationToken);
        Func<CancellationToken, Task>[] afterCommitActions = [.. _afterCommitActions];
        _afterCommitActions.Clear();

        //chiudo la transazione anche se il commit fallisce, così la sessione può aprirne un'altra; un commit fallito scarta le azioni rimandate, perché non si sa se i dati sono stati confermati
        _afterRollbackActions.Clear();
        try
        {
            if (_transactionManager != null) await _transactionManager.CommitAsync(cancellationToken);
            else if (transaction != null) await transaction.CommitAsync(cancellationToken);
        }
        finally
        {
            _transaction = null;
            _ownsManagedTransaction = false;
            if (transaction != null) await transaction.DisposeAsync();
        }

        //eseguo le azioni rimandate al commit, tutte anche se una fallisce, e poi rilancio gli errori: i dati restano confermati
        List<Exception> errors = [];
        foreach (Func<CancellationToken, Task> action in afterCommitActions)
        {
            try
            {
                await action(cancellationToken);
            }
            catch (Exception exception)
            {
                errors.Add(exception);
            }
        }
        if (errors.Count == 1) ExceptionDispatchInfo.Throw(errors[0]);
        if (errors.Count > 1) throw new AggregateException("More actions run after the commit failed; the data stays committed", errors);
    }

    /// <inheritdoc />
    public async Task RollbackTransactionAsync(CancellationToken cancellationToken = default)
    {
        CheckNotStreaming();
        DbTransaction? transaction = _transactionManager != null ? null : GetOwnedTransaction();
        if (_transactionManager != null && !_ownsManagedTransaction) throw new InvalidOperationException("The transaction belongs to the caller, who rolls it back");
        CheckNotRunningTransactionActions();
        _beforeCommitActions.Clear();
        _isCommitRefused = false;
        _afterCommitActions.Clear();

        //chiudo la transazione anche se il rollback fallisce, così la sessione può aprirne un'altra; tengo l'errore per eseguire comunque le azioni dopo il rollback, perché la transazione è finita
        Exception? rollbackError = null;
        try
        {
            if (_transactionManager != null) await _transactionManager.RollbackAsync(cancellationToken);
            else if (transaction != null) await transaction.RollbackAsync(cancellationToken);
        }
        catch (Exception exception)
        {
            rollbackError = exception;
        }
        finally
        {
            _transaction = null;
            _ownsManagedTransaction = false;
            _isCommitRefused = false;
            if (transaction != null) await transaction.DisposeAsync();
        }

        //rilancio l'errore del rollback e quelli delle azioni, che girano tutte anche se una fallisce
        List<Exception> errors = await RunAfterRollbackActionsAsync(cancellationToken);
        if (rollbackError != null) errors.Insert(0, rollbackError);
        if (errors.Count == 1) ExceptionDispatchInfo.Throw(errors[0]);
        if (errors.Count > 1) throw new AggregateException("The rollback or more actions run after it failed; nothing was committed", errors);
    }

    /// <inheritdoc />
    public Task RunInTransactionAsync(Func<CancellationToken, Task> action, Func<Exception, CancellationToken, Task<bool>>? exceptionHandler = null, CancellationToken cancellationToken = default) => RunInTransactionAsync(action, _defaultOptions, exceptionHandler, cancellationToken);

    /// <inheritdoc />
    public async Task RunInTransactionAsync(Func<CancellationToken, Task> action, TransactionOptions options, Func<Exception, CancellationToken, Task<bool>>? exceptionHandler = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (options.LockWaitTimeoutMs != null) throw new NotSupportedException("The wait for a lock is set through a QuerySession, which knows the database");
        IsolationLevel isolationLevel = options.IsolationLevel;
        //apro una transazione solo se la sessione non è già in una e la connessione è mia: altrimenti mi unisco, e commit e rollback spettano ad altri
        bool opens = !InTransaction && (_ownsTransactions || _transactionManager != null);
        if (opens)
        {
            await BeginTransactionAsync(options, cancellationToken);
        }
        else if (isolationLevel != IsolationLevel.Unspecified)
        {
            //rifiuto un livello diverso da quello della transazione aperta, che non si può cambiare; di una transazione aperta da altri prendo quello detto dal driver
            DbTransaction transaction = CurrentTransaction ?? throw new InvalidOperationException($"The isolation level {isolationLevel} needs a transaction, and those of an external connection belong to the caller: begin it before");
            IsolationLevel current = OwnsCurrentTransaction ? _isolationLevel : transaction.IsolationLevel;
            if (current == IsolationLevel.Unspecified) throw new InvalidOperationException($"The open transaction was begun without an isolation level and cannot become {isolationLevel}: ask for the level where the transaction begins");
            if (current != isolationLevel) throw new InvalidOperationException($"The open transaction has the isolation level {current} and cannot become {isolationLevel}: ask for the level where the transaction begins");
        }
        try
        {
            await action(cancellationToken);

            //eseguo qui le azioni prima del commit, così un loro errore annulla la transazione come quello dell'azione
            if (opens) await RunBeforeCommitActionsAsync(cancellationToken);
        }
        catch (Exception exception)
        {
            //annullo la transazione che ho aperto io e ignoro un errore del rollback o delle azioni dopo di esso, per non nascondere l'errore originale
            try
            {
                if (opens && (_transaction != null || _ownsManagedTransaction)) await RollbackTransactionAsync(CancellationToken.None);
            }
            catch (Exception)
            {
                //ignoro: l'errore da gestire è quello originale
            }

            //rilancio l'errore, a meno che il gestore del chiamante lo assorba
            if (exceptionHandler is null || await exceptionHandler(exception, cancellationToken)) throw;
            return;
        }

        //confermo fuori dal try: un errore del commit o delle azioni dopo il commit va al chiamante senza passare dal gestore, perché non c'è stato un rollback da gestire; non annullo il commit a metà, il suo esito resterebbe incerto
        if (opens) await CommitTransactionAsync(CancellationToken.None);
    }

    /// <inheritdoc />
    public async Task BeforeCommitAsync(Func<CancellationToken, Task> action, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(action);
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (InTransaction && !OwnsCurrentTransaction) throw new InvalidOperationException("The transaction of an external connection belongs to the caller, who commits it: run the action before its commit");

        //se sono in una transazione rimando l'azione al commit, altrimenti i dati sono già confermati e la eseguo subito
        if (InTransaction) _beforeCommitActions.Add(action);
        else await action(cancellationToken);
    }

    /// <inheritdoc />
    public Task AfterRollbackAsync(Func<CancellationToken, Task> action, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(action);
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (InTransaction && !OwnsCurrentTransaction) throw new InvalidOperationException("The transaction of an external connection belongs to the caller, who knows when it is rolled back: run the action after its rollback");

        //senza transazione non c'è niente da annullare, quindi l'azione non girerebbe mai
        if (InTransaction) _afterRollbackActions.Add(action);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public async Task AfterCommitAsync(Func<CancellationToken, Task> action, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(action);
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (InTransaction && !OwnsCurrentTransaction) throw new InvalidOperationException("The transaction of an external connection belongs to the caller, who knows when it is committed: run the action after its commit");

        //se sono in una transazione rimando l'azione al commit, altrimenti i dati sono già confermati e la eseguo subito
        if (InTransaction) _afterCommitActions.Add(action);
        else await action(cancellationToken);
    }

    /// <inheritdoc />
    public async Task ChangeDatabaseAsync(string database, CancellationToken cancellationToken = default)
    {
        if (!_ownsConnection) throw new InvalidOperationException("The database of an external connection belongs to the caller");
        DbConnection connection = await OpenConnectionAsync(cancellationToken);
        await connection.ChangeDatabaseAsync(database, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<int> ExecuteAsync(string sql, CommandOptions? options = null, CancellationToken cancellationToken = default)
    {
        await using DbCommand command = await GetCommandAsync(sql, options, cancellationToken);
        return await command.ExecuteNonQueryAsync(cancellationToken);
    }

    /// <inheritdoc />
    public async Task<TValue?> GetScalarAsync<TValue>(string sql, CommandOptions? options = null, CancellationToken cancellationToken = default)
    {
        await using DbCommand command = await GetCommandAsync(sql, options, cancellationToken);
        object? value = await command.ExecuteScalarAsync(cancellationToken);

        //converto il valore nel tipo richiesto: i driver restituiscono per esempio long per COUNT, anche se serve int
        if (value is null or DBNull) return default;
        if (value is TValue typed) return typed;
        Type target = Nullable.GetUnderlyingType(typeof(TValue)) ?? typeof(TValue);
        if (target.IsEnum) return (TValue)Enum.ToObject(target, value);
        return (TValue)Convert.ChangeType(value, target, CultureInfo.InvariantCulture);
    }

    /// <inheritdoc />
    public async Task<DbCommandReader> GetReaderAsync(string sql, CommandOptions? options = null, CancellationToken cancellationToken = default)
    {
        DbCommand command = await GetCommandAsync(sql, options, cancellationToken);

        //chiudo il comando se l'esecuzione fallisce, perché il chiamante non lo riceve
        try
        {
            return new DbCommandReader(command, await command.ExecuteReaderAsync(cancellationToken));
        }
        catch
        {
            await command.DisposeAsync();
            throw;
        }
    }

    /// <inheritdoc />
    public async Task<List<TRow>> GetRowsAsync<TRow>(string sql, Func<DbDataReader, TRow> hydrate, CommandOptions? options = null, CancellationToken cancellationToken = default)
    {
        //rifiuto subito una funzione di lettura nulla, che si ha passando null al posto dei parametri nella versione generica senza funzione
        ArgumentNullException.ThrowIfNull(hydrate);
        await using DbCommandReader result = await GetReaderAsync(sql, options, cancellationToken);
        List<TRow> rows = [];
        while (await result.Reader.ReadAsync(cancellationToken))
        {
            rows.Add(hydrate(result.Reader));
        }
        return rows;
    }

    /// <inheritdoc />
    public async Task<DataSet> GetDataSetAsync(string sql, CommandOptions? options = null, CancellationToken cancellationToken = default)
    {
        await using DbCommandReader result = await GetReaderAsync(sql, options, cancellationToken);

        //carico un risultato per tabella, finché il lettore ne ha
        DataSet dataSet = new();
        do
        {
            dataSet.Tables.Add(await CreateTableAsync(result.Reader, $"Table{dataSet.Tables.Count}", cancellationToken));
        }
        while (await result.Reader.NextResultAsync(cancellationToken));
        return dataSet;
    }

    /// <inheritdoc />
    public async Task<DataTable> GetDataTableAsync(string sql, CommandOptions? options = null, CancellationToken cancellationToken = default)
    {
        await using DbCommandReader result = await GetReaderAsync(sql, options, cancellationToken);
        return await CreateTableAsync(result.Reader, "Table0", cancellationToken);
    }

    /// <inheritdoc />
    public async Task<DataView> GetDataViewAsync(string sql, CommandOptions? options = null, CancellationToken cancellationToken = default) => new(await GetDataTableAsync(sql, options, cancellationToken));

    /// <inheritdoc />
    public async Task<DataRowView?> GetDataRowViewAsync(string sql, CommandOptions? options = null, CancellationToken cancellationToken = default)
    {
        DataView view = await GetDataViewAsync(sql, options, cancellationToken);
        return view.Count > 0 ? view[0] : null;
    }

    /// <summary>
    /// Rolls back the transaction left open, if the session owns it, and closes the connection it owns or the external one it opened
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        _disposed = true;
        _beforeCommitActions.Clear();
        _afterCommitActions.Clear();
        _afterRollbackActions.Clear();

        //se la connessione è del chiamante la chiudo solo se l'ho aperta io; una transazione che ho aperto con il gestore e non ho concluso la annullo
        if (!_ownsConnection)
        {
            if (_ownsManagedTransaction && _transactionManager != null) await _transactionManager.RollbackAsync();
            _ownsManagedTransaction = false;
            if (_ownsTransactions && _transaction != null) await _transaction.DisposeAsync();
            _transaction = null;
            if (_openedExternalConnection && _connection != null) await _connection.CloseAsync();
            return;
        }

        //chiudo la transazione rimasta aperta, che i provider annullano se non confermata, e in ogni caso la connessione
        try
        {
            if (_transaction != null) await _transaction.DisposeAsync();
        }
        finally
        {
            _transaction = null;
            if (_connection != null) await _connection.DisposeAsync();
            _connection = null;
        }
    }

    /// <summary>
    /// Rolls back the transaction left open, if the session owns it, and closes the connection it owns or the external one it opened,
    /// for the callers that cannot wait, such as a dependency injection scope disposed synchronously
    /// </summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _beforeCommitActions.Clear();
        _afterCommitActions.Clear();
        _afterRollbackActions.Clear();

        //se la connessione è del chiamante la chiudo solo se l'ho aperta io; una transazione che ho aperto con il gestore e non ho concluso la annullo, aspettando l'esito perché qui non posso essere asincrono
        if (!_ownsConnection)
        {
            if (_ownsManagedTransaction && _transactionManager != null) _transactionManager.RollbackAsync().GetAwaiter().GetResult();
            _ownsManagedTransaction = false;
            if (_ownsTransactions) _transaction?.Dispose();
            _transaction = null;
            if (_openedExternalConnection && _connection != null) _connection.Close();
            return;
        }

        //chiudo la transazione rimasta aperta, che i provider annullano se non confermata, e in ogni caso la connessione
        try
        {
            _transaction?.Dispose();
        }
        finally
        {
            _transaction = null;
            _connection?.Dispose();
            _connection = null;
        }
    }

    /// <summary>
    /// Sets the name and the value of a parameter, with its type when the value has one (<see cref="DbParameterValue"/>), otherwise deduced by the driver
    /// </summary>
    /// <param name="parameter">The parameter created by the driver</param>
    /// <param name="name">The parameter name</param>
    /// <param name="value">The value, or null for NULL</param>
    /// <returns>The same parameter</returns>
    private static DbParameter SetParameter(DbParameter parameter, string name, object? value)
    {
        parameter.ParameterName = name;
        if (value is not DbParameterValue typed)
        {
            parameter.Value = value ?? DBNull.Value;
            return parameter;
        }

        //imposto il tipo prima del valore, così il driver non lo deduce, e solo le misure indicate
        parameter.DbType = typed.DbType;
        parameter.Value = typed.Value ?? DBNull.Value;
        if (typed.Size is { } size)
        {
            parameter.Size = size;
        }
        if (typed.Precision is { } precision)
        {
            parameter.Precision = precision;
        }
        if (typed.Scale is { } scale)
        {
            parameter.Scale = scale;
        }
        return parameter;
    }

    /// <summary>
    /// Gets the connection of the session, creating it from the data source and opening it when needed
    /// </summary>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <returns>The open connection</returns>
    /// <exception cref="ObjectDisposedException">Thrown when the session has been disposed</exception>
    /// <exception cref="InvalidOperationException">Thrown when the connection broke during a transaction, or a loop is reading rows one at a time on it</exception>
    private async Task<DbConnection> OpenConnectionAsync(CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        CheckNotStreaming();
        _connection ??= (_dataSource ?? throw new InvalidOperationException("The session has no connection")).CreateConnection();

        //chiudo una connessione interrotta prima di riaprirla, perché i provider non riaprono una connessione in stato Broken
        if (_connection.State == ConnectionState.Broken)
        {
            //se era in corso una transazione la considero persa e lo segnalo: riaprendo in silenzio i comandi seguenti non sarebbero più atomici
            bool hadTransaction = _ownsTransactions ? _transaction != null : InTransaction;
            if (_ownsTransactions) _transaction = null;
            await _connection.CloseAsync();
            if (hadTransaction)
            {
                //la transazione persa vale come annullata: scarto le azioni del commit ed eseguo quelle dopo il rollback
                _beforeCommitActions.Clear();
                _afterCommitActions.Clear();
                _isCommitRefused = false;
                List<Exception> errors = await RunAfterRollbackActionsAsync(cancellationToken);
                throw new InvalidOperationException("The connection broke during a transaction, which is lost: start the work again", errors.Count > 0 ? new AggregateException(errors) : null);
            }
        }
        if (_connection.State != ConnectionState.Open)
        {
            await _connection.OpenAsync(cancellationToken);
            if (!_ownsConnection) _openedExternalConnection = true;
        }
        return _connection;
    }

    /// <summary>
    /// Runs the actions registered to run before the commit, in order and also those added while they run, until none is left;
    /// when one throws the others and the actions after the commit are dropped, and the transaction stays open for the caller to roll it back
    /// </summary>
    /// <param name="cancellationToken">Cancels the actions</param>
    private async Task RunBeforeCommitActionsAsync(CancellationToken cancellationToken)
    {
        //scorro la coda per posizione, così un'azione aggiunta mentre le altre girano viene eseguita nello stesso commit
        _isRunningBeforeCommit = true;
        try
        {
            for (int index = 0; index < _beforeCommitActions.Count; index++)
            {
                await _beforeCommitActions[index](cancellationToken);
            }
        }
        catch
        {
            //senza commit le azioni dopo il commit non devono girare, e un nuovo commit salterebbe le azioni non eseguite: la transazione si può solo annullare
            _afterCommitActions.Clear();
            _isCommitRefused = true;
            throw;
        }
        finally
        {
            _beforeCommitActions.Clear();
            _isRunningBeforeCommit = false;
        }
    }

    /// <summary>
    /// Runs the actions registered to run after the rollback, all of them even when one fails, and empties the queue
    /// </summary>
    /// <param name="cancellationToken">Cancels the actions</param>
    /// <returns>The errors of the actions that failed, in order</returns>
    private async Task<List<Exception>> RunAfterRollbackActionsAsync(CancellationToken cancellationToken)
    {
        Func<CancellationToken, Task>[] actions = [.. _afterRollbackActions];
        _afterRollbackActions.Clear();
        List<Exception> errors = [];
        _isRunningAfterRollback = true;
        try
        {
            foreach (Func<CancellationToken, Task> action in actions)
            {
                try
                {
                    await action(cancellationToken);
                }
                catch (Exception exception)
                {
                    errors.Add(exception);
                }
            }
        }
        finally
        {
            _isRunningAfterRollback = false;
        }
        return errors;
    }

    /// <summary>
    /// Refuses to begin, commit or roll back a transaction from an action that runs before the commit or after the rollback of a transaction
    /// </summary>
    /// <exception cref="InvalidOperationException">Thrown when the actions before the commit or after the rollback are running</exception>
    private void CheckNotRunningTransactionActions()
    {
        if (_isRunningBeforeCommit) throw new InvalidOperationException("An action before the commit cannot begin, commit or roll back a transaction: the commit in progress does it");
        if (_isRunningAfterRollback) throw new InvalidOperationException("An action after the rollback cannot begin, commit or roll back a transaction: begin it after the rollback");
    }

    /// <summary>
    /// Refuses to use the connection while a loop is reading rows one at a time on it, on every database, also where the driver would allow it
    /// </summary>
    /// <exception cref="InvalidOperationException">Thrown when a loop is reading rows</exception>
    private void CheckNotStreaming()
    {
        if (IsStreaming)
        {
            throw new InvalidOperationException("The session is reading rows one at a time and its connection is busy until the loop ends: use another session inside the loop, or read the rows in blocks with a limit");
        }
    }

    /// <summary>
    /// Gets the transaction opened by the session, to commit or roll it back
    /// </summary>
    /// <returns>The transaction</returns>
    /// <exception cref="InvalidOperationException">Thrown when the transactions belong to the caller or no transaction is open</exception>
    /// <exception cref="ObjectDisposedException">Thrown when the session has been disposed</exception>
    private DbTransaction GetOwnedTransaction()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (!_ownsTransactions) throw new InvalidOperationException("The transactions of an external connection belong to the caller");
        return _transaction ?? throw new InvalidOperationException("No transaction is open");
    }

    /// <summary>
    /// Creates a data table with the current result of a reader, with one column for each field of the result
    /// </summary>
    /// <param name="reader">The reader, positioned before the first row of the result</param>
    /// <param name="tableName">The name of the table</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <returns>The table</returns>
    private static async Task<DataTable> CreateTableAsync(DbDataReader reader, string tableName, CancellationToken cancellationToken)
    {
        //creo le colonne dai campi del risultato, poi leggo le righe senza bloccare il thread
        DataTable table = new(tableName);
        for (int i = 0; i < reader.FieldCount; i++)
        {
            //rendo unico il nome di una colonna ripetuta (es. due colonne id da tabelle diverse), che la tabella non accetterebbe
            string name = reader.GetName(i);
            string unique = name;
            for (int suffix = 1; table.Columns.Contains(unique); suffix++)
            {
                unique = $"{name}{suffix}";
            }
            table.Columns.Add(unique, reader.GetFieldType(i));
        }

        object[] values = new object[reader.FieldCount];
        while (await reader.ReadAsync(cancellationToken))
        {
            reader.GetValues(values);
            table.Rows.Add(values);
        }
        return table;
    }
}
