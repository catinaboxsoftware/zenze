using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Threading.Tasks;
using MySqlConnector;
using Xunit;
using Zenze.Ado;
using Zenze.Providers.MySql;
using Zenze.Queries.Sessions;
using Zenze.Queries.Statements;

namespace Zenze.IntegrationTests;

/// <summary>
/// Runs the plain session and the query session on a real MySQL server: SQL text, rows and data tables, queries, real transactions and named locks.
/// </summary>
/// <param name="db">The MySQL server shared by the collection</param>
[Collection("mysql")]
public sealed class DbSessionMySqlTests(MySqlFixture db)
{
    /// <summary>
    /// Prepares on the server only the commands that ask for it, by the choice of the query or of the session, also in a batch.
    /// </summary>
    [Fact]
    public async Task PreparesOnlyTheCommandsThatAskForIt()
    {
        await using MySqlDataSource source = new(db.ConnectionString);
        await using QuerySession session = new(source, MySqlDialect.Instance);
        await PrepareScenario.RunAsync(session, PrepareScenario.CountMySqlPreparesAsync);
    }

    /// <summary>
    /// Checks that the plain session runs SQL text with parameters, reads rows with a read function, a raw reader, a data table (repeated column names made unique), a data row view and a data set, and changes database.
    /// </summary>
    [Fact]
    public async Task PlainSessionRunsSqlText()
    {
        await using MySqlDataSource dataSource = new(db.ConnectionString);
        await using DbSession session = new(dataSource);
        await session.ExecuteAsync("CREATE TABLE session_items (id INT PRIMARY KEY, name VARCHAR(20) NULL)");
        await session.ExecuteAsync("INSERT INTO session_items VALUES (@a, @na), (@b, @nb)", new Dictionary<string, object?> { ["@a"] = 1, ["@na"] = "a", ["@b"] = 2, ["@nb"] = null });

        List<TestItem> items = await session.GetRowsAsync("SELECT id, name FROM session_items ORDER BY id", TestItem.Read);
        Assert.Equal(new[] { (1, "a"), (2, (string?)null) }, items.Select(item => (item.Id, item.Name)).ToArray());
        List<string> names = await session.GetRowsAsync("SELECT name FROM session_items ORDER BY id", reader => reader.IsDBNull(0) ? "-" : reader.GetString(0));
        Assert.Equal(new[] { "a", "-" }, names.ToArray());
        Assert.Equal(2, await session.GetScalarAsync<int>("SELECT COUNT(*) FROM session_items"));

        await using (DbCommandReader result = await session.GetReaderAsync("SELECT id FROM session_items ORDER BY id"))
        {
            Assert.True(await result.Reader.ReadAsync());
            Assert.Equal(1, result.Reader.GetInt32(0));
        }

        DataTable table = await session.GetDataTableAsync("SELECT id, name FROM session_items ORDER BY id");
        Assert.Equal(2, table.Rows.Count);
        Assert.Equal(DBNull.Value, table.Rows[1]["name"]);
        DataRowView? first = await session.GetDataRowViewAsync("SELECT name FROM session_items WHERE id = @id", new Dictionary<string, object?> { ["@id"] = 1 });
        Assert.Equal("a", first?["name"]);
        Assert.Null(await session.GetDataRowViewAsync("SELECT name FROM session_items WHERE id = 99"));
        DataSet dataSet = await session.GetDataSetAsync("SELECT id FROM session_items; SELECT name FROM session_items");
        Assert.Equal(2, dataSet.Tables.Count);
        DataTable repeated = await session.GetDataTableAsync("SELECT 1 AS id, 2 AS id, 3 AS id1");
        Assert.Equal(new[] { "id", "id1", "id11" }, repeated.Columns.Cast<DataColumn>().Select(column => column.ColumnName).ToArray());

        await session.ChangeDatabaseAsync("information_schema");
        Assert.Equal("information_schema", await session.GetScalarAsync<string>("SELECT DATABASE()"));
    }

    /// <summary>
    /// Checks that the query session builds the queries with its dialect and runs them through the plain session it wraps.
    /// </summary>
    [Fact]
    public async Task QuerySessionRunsQueries()
    {
        await using MySqlDataSource dataSource = new(db.ConnectionString);
        await using QuerySession session = new(dataSource, MySqlDialect.Instance);
        await session.ExecuteAsync("CREATE TABLE session_query (id INT PRIMARY KEY, name VARCHAR(20) NULL)");
        await session.ExecuteAsync(new InsertQuery().Into("session_query").Values(("id", 1), ("name", "a")).NextRow().Values(("id", 2), ("name", null)));

        List<TestItem> items = await session.GetRowsAsync(new SelectQuery().From("session_query").OrderBy("id"), TestItem.Read);
        Assert.Equal(new[] { (1, "a"), (2, (string?)null) }, items.Select(item => (item.Id, item.Name)).ToArray());
        Assert.Equal(2, await session.GetScalarAsync<int>(new SelectQuery().SelectCount().From("session_query")));
        Assert.Single((await session.GetDataTableAsync(new SelectQuery().From("session_query").Limit(1))).Rows);
    }

    /// <summary>
    /// Checks that an automatic transaction commits on success and rolls back on error, rethrowing it unless the handler absorbs it;
    /// a nested one joins the outer transaction, so the outer rollback undoes it, and its handler is called there too.
    /// </summary>
    [Fact]
    public async Task RunInTransactionCommitsRollsBackAndJoins()
    {
        await using MySqlDataSource dataSource = new(db.ConnectionString);
        await using DbSession session = new(dataSource);
        await session.ExecuteAsync("CREATE TABLE session_tx (id INT PRIMARY KEY)");
        Task<int> InsertAsync(int id) => session.ExecuteAsync($"INSERT INTO session_tx VALUES ({id})");

        await session.RunInTransactionAsync(async ct => await InsertAsync(1));
        await Assert.ThrowsAsync<InvalidOperationException>(() => session.RunInTransactionAsync(async ct =>
        {
            await InsertAsync(2);
            throw new InvalidOperationException("error after the insert");
        }));
        await session.RunInTransactionAsync(async ct =>
        {
            await InsertAsync(3);
            throw new InvalidOperationException("absorbed by the handler");
        }, (exception, ct) => Task.FromResult(false));

        await session.BeginTransactionAsync();
        await session.RunInTransactionAsync(async ct => await InsertAsync(4));
        await session.RunInTransactionAsync(async ct => throw new InvalidOperationException("absorbed inside the outer transaction"), (exception, ct) => Task.FromResult(false));
        Assert.True(session.InTransaction);
        await session.RollbackTransactionAsync();

        Assert.Equal(1, await session.GetScalarAsync<int>("SELECT COUNT(*) FROM session_tx"));
    }

    /// <summary>
    /// Checks that an action registered after the commit runs once the data is committed, also from a joined transaction; a rollback drops it, without a transaction it runs at once,
    /// and the error of an action is thrown by the commit while the data stays committed.
    /// </summary>
    [Fact]
    public async Task AfterCommitRunsOnlyOnCommittedData()
    {
        await using MySqlDataSource dataSource = new(db.ConnectionString);
        await using DbSession session = new(dataSource);
        await session.ExecuteAsync("DROP TABLE IF EXISTS after_commit_items; CREATE TABLE after_commit_items (id INT PRIMARY KEY)");
        List<string> log = [];

        //rimando l'azione al commit della transazione esterna, anche se la registro da una transazione annidata
        await session.RunInTransactionAsync(async ct =>
        {
            await session.ExecuteAsync("INSERT INTO after_commit_items VALUES (1)", null, cancellationToken: ct);
            await session.RunInTransactionAsync(async innerToken => await session.AfterCommitAsync(async _ => log.Add($"committed {await session.GetScalarAsync<long>("SELECT COUNT(*) FROM after_commit_items")}"), innerToken), cancellationToken: ct);
            Assert.Empty(log);
        });
        Assert.Equal(new[] { "committed 1" }, log);

        //scarto l'azione di una transazione annullata
        await Assert.ThrowsAsync<InvalidOperationException>(() => session.RunInTransactionAsync(async ct =>
        {
            await session.AfterCommitAsync(_ => Task.Run(() => log.Add("rolled back")), ct);
            throw new InvalidOperationException("rollback");
        }));
        await session.AfterCommitAsync(_ => Task.Run(() => log.Add("at once")));
        Assert.Equal(new[] { "committed 1", "at once" }, log);

        //rilancio l'errore di un'azione dopo il commit, che resta valido
        await Assert.ThrowsAsync<TimeoutException>(() => session.RunInTransactionAsync(async ct =>
        {
            await session.ExecuteAsync("INSERT INTO after_commit_items VALUES (2)", null, cancellationToken: ct);
            await session.AfterCommitAsync(_ => throw new TimeoutException("after"), ct);
        }));
        Assert.Equal(2L, await session.GetScalarAsync<long>("SELECT COUNT(*) FROM after_commit_items"));
    }

    /// <summary>
    /// Checks that disposing a session rolls back the transaction it left open; on an external connection the session uses the caller's transaction and refuses to manage transactions.
    /// </summary>
    [Fact]
    public async Task DisposalRollsBackAndExternalConnectionJoinsTheCallerTransaction()
    {
        await using MySqlDataSource dataSource = new(db.ConnectionString);
        await using DbSession check = new(dataSource);
        await check.ExecuteAsync("CREATE TABLE session_ext (id INT PRIMARY KEY)");

        //lascio aperta una transazione e chiudo la sessione: l'inserimento non deve restare
        await using (DbSession abandoned = new(dataSource))
        {
            await abandoned.BeginTransactionAsync();
            await abandoned.ExecuteAsync("INSERT INTO session_ext VALUES (1)");
        }

        Assert.Equal(0, await check.GetScalarAsync<int>("SELECT COUNT(*) FROM session_ext"));

        //lavoro nella transazione del chiamante: la sessione non la gestisce, e il rollback del chiamante annulla l'inserimento
        await using MySqlConnection connection = await dataSource.OpenConnectionAsync();
        await using MySqlTransaction transaction = await connection.BeginTransactionAsync();
        await using (DbSession external = new(connection, transaction))
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() => external.BeginTransactionAsync());
            await external.RunInTransactionAsync(async ct => await external.ExecuteAsync("INSERT INTO session_ext VALUES (2)", cancellationToken: ct));
        }
        await transaction.RollbackAsync();

        Assert.Equal(0, await check.GetScalarAsync<int>("SELECT COUNT(*) FROM session_ext"));
    }

    /// <summary>
    /// Checks that a session on an external connection with a transaction manager joins the transaction that the caller begins after the session was created, and works without one before it begins and after it ends.
    /// </summary>
    [Fact]
    public async Task ExternalConnectionFollowsTheCurrentTransactionOfTheCaller()
    {
        await using MySqlDataSource dataSource = new(db.ConnectionString);
        await using DbSession check = new(dataSource);
        await check.ExecuteAsync("CREATE TABLE session_lazy (id INT PRIMARY KEY)");
        await using MySqlConnection connection = await dataSource.OpenConnectionAsync();
        TestTransactionManager manager = new(connection);
        await using DbSession external = new(connection, manager);

        //senza transazione scrivo subito
        Assert.False(external.InTransaction);
        await external.ExecuteAsync("INSERT INTO session_lazy VALUES (1)");

        //il chiamante apre la transazione dopo la creazione della sessione: la sessione la usa e il rollback annulla l'inserimento
        await manager.BeginAsync(new TransactionOptions());
        Assert.True(external.InTransaction);
        await external.ExecuteAsync("INSERT INTO session_lazy VALUES (2)");
        await Assert.ThrowsAsync<InvalidOperationException>(() => external.CommitTransactionAsync());
        await manager.RollbackAsync();

        Assert.False(external.InTransaction);
        Assert.Equal(new[] { 1 }, await check.GetRowsAsync("SELECT id FROM session_lazy", reader => reader.GetInt32(0)));
    }

    /// <summary>
    /// Checks that without a transaction of the caller a session with a transaction manager begins one through the manager for RunInTransactionAsync, so that more commands are atomic:
    /// it commits on success, rolls back on failure, runs the after-commit actions only after the commit, and joins a transaction of the caller without ending it.
    /// </summary>
    [Fact]
    public async Task ExternalConnectionBeginsTransactionsThroughTheManager()
    {
        await using MySqlDataSource dataSource = new(db.ConnectionString);
        await using DbSession check = new(dataSource);
        await check.ExecuteAsync("CREATE TABLE session_managed (id INT PRIMARY KEY)");
        await using MySqlConnection connection = await dataSource.OpenConnectionAsync();
        TestTransactionManager manager = new(connection);
        await using DbSession external = new(connection, manager);

        //un errore a metà annulla tutto
        await Assert.ThrowsAsync<InvalidOperationException>(() => external.RunInTransactionAsync(async ct =>
        {
            await external.ExecuteAsync("INSERT INTO session_managed VALUES (1)", cancellationToken: ct);
            throw new InvalidOperationException("fails");
        }));
        Assert.Equal(0, await check.GetScalarAsync<int>("SELECT COUNT(*) FROM session_managed"));
        Assert.False(external.InTransaction);

        //con il successo conferma, e le azioni dopo il commit girano dopo
        bool committedWhenRun = false;
        await external.RunInTransactionAsync(async ct =>
        {
            await external.ExecuteAsync("INSERT INTO session_managed VALUES (2)", cancellationToken: ct);
            await external.AfterCommitAsync(async token => committedWhenRun = await check.GetScalarAsync<int>("SELECT COUNT(*) FROM session_managed", cancellationToken: token) == 1, ct);
        });
        Assert.True(committedWhenRun);

        //dentro una transazione del chiamante mi unisco: non confermo, e il rollback del chiamante annulla l'inserimento
        await manager.BeginAsync(new TransactionOptions());
        await external.RunInTransactionAsync(async ct => await external.ExecuteAsync("INSERT INTO session_managed VALUES (3)", cancellationToken: ct));
        Assert.True(external.InTransaction);
        await manager.RollbackAsync();
        Assert.Equal(1, await check.GetScalarAsync<int>("SELECT COUNT(*) FROM session_managed"));
    }

    /// <summary>
    /// Checks that a named lock excludes another session until it is released.
    /// </summary>
    [Fact]
    public async Task NamedLockExcludesOtherSessions()
    {
        await using MySqlDataSource dataSource = new(db.ConnectionString);
        await using DbSession first = new(dataSource);
        await using DbSession second = new(dataSource);

        MySqlNamedLock? held = await first.AcquireLockAsync("zenze_test_lock", TimeSpan.Zero);
        Assert.NotNull(held);
        Assert.Null(await second.AcquireLockAsync("zenze_test_lock", TimeSpan.Zero));

        await held.DisposeAsync();
        await using MySqlNamedLock? taken = await second.AcquireLockAsync("zenze_test_lock", TimeSpan.Zero);
        Assert.NotNull(taken);
    }

    /// <summary>
    /// Checks that a lock name longer than the limit of MySQL becomes its SHA-256, so the lock is taken and two different long names stay different;
    /// an empty name is refused.
    /// </summary>
    [Fact]
    public async Task NamedLockShortensLongNames()
    {
        await using MySqlDataSource dataSource = new(db.ConnectionString);
        await using DbSession first = new(dataSource);
        await using DbSession second = new(dataSource);
        string longName = new('a', 100);

        await using MySqlNamedLock? held = await first.AcquireLockAsync(longName, TimeSpan.Zero);
        Assert.NotNull(held);
        Assert.Equal(64, held.Name.Length);
        Assert.Null(await second.AcquireLockAsync(longName, TimeSpan.Zero));
        await using MySqlNamedLock? other = await second.AcquireLockAsync(new string('a', 101), TimeSpan.Zero);
        Assert.NotNull(other);
        await Assert.ThrowsAsync<ArgumentException>(() => second.AcquireLockAsync(" ", TimeSpan.Zero));
    }

    /// <summary>
    /// Checks that the work runs with the lock held and releases it after, also when it fails; when the lock is held by another session the work does not run.
    /// </summary>
    [Fact]
    public async Task RunLockedRunsTheWorkHoldingTheLock()
    {
        await using MySqlDataSource dataSource = new(db.ConnectionString);
        await using DbSession first = new(dataSource);
        await using DbSession second = new(dataSource);

        bool isHeldDuringWork = false;
        Assert.True(await first.RunLockedAsync("zenze_run_locked", TimeSpan.Zero, async _ => isHeldDuringWork = await second.AcquireLockAsync("zenze_run_locked", TimeSpan.Zero) == null));
        Assert.True(isHeldDuringWork);

        //con il lock tenuto da un'altra sessione il lavoro non gira
        await using MySqlNamedLock? held = await second.AcquireLockAsync("zenze_run_locked", TimeSpan.Zero);
        Assert.NotNull(held);
        bool isRun = false;
        Assert.False(await first.RunLockedAsync("zenze_run_locked", TimeSpan.Zero, _ =>
        {
            isRun = true;
            return Task.CompletedTask;
        }));
        Assert.False(isRun);
        await held.DisposeAsync();

        //il lock viene rilasciato anche se il lavoro fallisce
        await Assert.ThrowsAsync<InvalidOperationException>(() => first.RunLockedAsync("zenze_run_locked", TimeSpan.Zero, _ => throw new InvalidOperationException("work failed")));
        await using MySqlNamedLock? again = await second.AcquireLockAsync("zenze_run_locked", TimeSpan.Zero);
        Assert.NotNull(again);
    }

    /// <summary>
    /// Checks that a transaction with an isolation level reads the changes of the others as that level says, the next one has the default again, and an action with a level joins only a transaction with the same level.
    /// </summary>
    [Fact]
    public async Task TransactionsUseTheIsolationLevelAsked()
    {
        await using MySqlDataSource source = new(db.ConnectionString);
        await IsolationLevelScenario.RunJoinsAsync(source);
        await IsolationLevelScenario.RunReadsAsync(source, true);
    }

    /// <summary>
    /// Checks that a transaction waits for a lock as long as it asks and the wait is put back when it ends, also on the pooled connection.
    /// </summary>
    [Fact]
    public async Task TransactionWaitsForALockAsLongAsItAsks()
    {
        await using MySqlDataSource source = new(db.ConnectionString);
        await LockWaitScenario.RunAsync(source, MySqlDialect.Instance, "SELECT @@SESSION.innodb_lock_wait_timeout", "1");
    }

    /// <summary>
    /// Checks that the actions registered before the commit run inside the transaction, in order and until none is left, and a failure commits nothing.
    /// </summary>
    [Fact]
    public async Task ActionsRunBeforeTheCommit()
    {
        await using MySqlDataSource source = new(db.ConnectionString);
        await BeforeCommitScenario.RunAsync(source, MySqlDialect.Instance, "CREATE TABLE template (id INT AUTO_INCREMENT PRIMARY KEY, name VARCHAR(50) NOT NULL UNIQUE, notes VARCHAR(200) NULL, created_at DATETIME NOT NULL, status ENUM('draft','published') NOT NULL DEFAULT 'draft', updated_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP, name_length INT AS (CHAR_LENGTH(name)) VIRTUAL)");
    }

    /// <summary>
    /// Checks that when the connection breaks during a transaction the session says that the transaction is lost, runs the actions registered for the rollback and drops those of the commit.
    /// </summary>
    [Fact]
    public async Task BrokenConnectionCountsAsARollback()
    {
        string rootConnectionString = new MySqlConnectionStringBuilder(db.ConnectionString) { UserID = "root" }.ConnectionString;
        await using MySqlDataSource dataSource = new(rootConnectionString);
        await using DbSession session = new(dataSource);
        await using DbSession killer = new(dataSource);
        List<string> log = [];
        await session.BeginTransactionAsync();
        long connectionId = await session.GetScalarAsync<long>("SELECT CONNECTION_ID()");
        await session.AfterRollbackAsync(_ => Task.Run(() => log.Add("rolled back")));
        await session.AfterCommitAsync(_ => Task.Run(() => log.Add("committed")));

        //chiudo la connessione dal server: il primo comando fallisce, il successivo dice che la transazione è persa
        await killer.ExecuteAsync($"KILL {connectionId}");
        await Assert.ThrowsAnyAsync<Exception>(() => session.GetScalarAsync<int>("SELECT 1"));
        InvalidOperationException lost = await Assert.ThrowsAsync<InvalidOperationException>(() => session.GetScalarAsync<int>("SELECT 1"));
        Assert.Contains("lost", lost.Message);
        Assert.Equal(["rolled back"], log);
        Assert.False(session.InTransaction);
        Assert.Equal(1, await session.GetScalarAsync<int>("SELECT 1"));
    }
}
