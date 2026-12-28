using System;
using System.Data;
using System.Threading;
using System.Threading.Tasks;
using Xunit;
using Zenze.Ado;
using Zenze.Providers.MariaDb;
using Zenze.Providers.MySql;
using Zenze.Providers.PostgreSql;
using Zenze.Providers.Sqlite;
using Zenze.Providers.SqlServer;
using Zenze.Queries.Dialects;
using Zenze.Queries.Sessions;
using Zenze.Tests.Support;

namespace Zenze.Tests;

/// <summary>
/// Protects the wait for a lock of a transaction: the values accepted, the statement each database gets, when it is set and put back,
/// and the transactions that cannot change it.
/// </summary>
public sealed class LockWaitTimeoutTests
{
    /// <summary>
    /// Checks that the options accept a wait from one millisecond to <see cref="int.MaxValue"/> and the infinite one, and none; zero and a wait above the limit are refused.
    /// </summary>
    [Fact]
    public void OptionsRefuseZeroAndWaitsAboveTheLimit()
    {
        Assert.Null(new TransactionOptions().LockWaitTimeoutMs);
        Assert.Equal(1u, new TransactionOptions { LockWaitTimeoutMs = 1 }.LockWaitTimeoutMs);
        Assert.Equal((uint)int.MaxValue, new TransactionOptions { LockWaitTimeoutMs = int.MaxValue }.LockWaitTimeoutMs);
        Assert.Equal(uint.MaxValue, new TransactionOptions { LockWaitTimeoutMs = TransactionOptions.INFINITE_LOCK_WAIT }.LockWaitTimeoutMs);
        Assert.Throws<ArgumentOutOfRangeException>(() => new TransactionOptions { LockWaitTimeoutMs = 0 });
        Assert.Throws<ArgumentOutOfRangeException>(() => new TransactionOptions { LockWaitTimeoutMs = (uint)int.MaxValue + 1 });
        Assert.Throws<ArgumentOutOfRangeException>(() => new TransactionOptions { LockWaitTimeoutMs = TransactionOptions.INFINITE_LOCK_WAIT - 1 });
    }

    /// <summary>
    /// Checks that each dialect writes the wait in the unit of its database: MySQL and MariaDB in whole seconds rounded up, with a limit for the infinite wait,
    /// PostgreSQL and SQL Server in milliseconds, each with its own value for the infinite wait; PostgreSQL has nothing to put back, SQLite refuses the wait.
    /// </summary>
    [Fact]
    public void DialectsWriteTheWaitInTheUnitOfTheirDatabase()
    {
        foreach (SqlDialectBase mysql in new SqlDialectBase[] { MySqlDialect.Instance, MariaDbDialect.Instance })
        {
            Assert.Equal("SET SESSION innodb_lock_wait_timeout = 1", mysql.GetLockWaitTimeoutSql(1));
            Assert.Equal("SET SESSION innodb_lock_wait_timeout = 1", mysql.GetLockWaitTimeoutSql(1000));
            Assert.Equal("SET SESSION innodb_lock_wait_timeout = 2", mysql.GetLockWaitTimeoutSql(1001));
            Assert.Equal("SET SESSION innodb_lock_wait_timeout = 20", mysql.GetLockWaitTimeoutSql(20000));
            Assert.Equal("SET SESSION innodb_lock_wait_timeout = DEFAULT", mysql.GetLockWaitTimeoutRestoreSql());
        }
        Assert.Equal("SET SESSION innodb_lock_wait_timeout = 1073741824", MySqlDialect.Instance.GetLockWaitTimeoutSql(TransactionOptions.INFINITE_LOCK_WAIT));
        Assert.Equal("SET SESSION innodb_lock_wait_timeout = 100000000", MariaDbDialect.Instance.GetLockWaitTimeoutSql(TransactionOptions.INFINITE_LOCK_WAIT));
        Assert.Equal("SET LOCAL lock_timeout = 500", PostgreSqlDialect.Instance.GetLockWaitTimeoutSql(500));
        Assert.Equal("SET LOCAL lock_timeout = 0", PostgreSqlDialect.Instance.GetLockWaitTimeoutSql(TransactionOptions.INFINITE_LOCK_WAIT));
        Assert.Null(PostgreSqlDialect.Instance.GetLockWaitTimeoutRestoreSql());
        Assert.Equal("SET LOCK_TIMEOUT 500", SqlServerDialect.Instance.GetLockWaitTimeoutSql(500));
        Assert.Equal("SET LOCK_TIMEOUT -1", SqlServerDialect.Instance.GetLockWaitTimeoutSql(TransactionOptions.INFINITE_LOCK_WAIT));
        Assert.Equal("SET LOCK_TIMEOUT -1", SqlServerDialect.Instance.GetLockWaitTimeoutRestoreSql());
        Assert.Throws<NotSupportedException>(() => SqliteDialect.Instance.GetLockWaitTimeoutSql(500));
        Assert.Null(SqliteDialect.Instance.GetLockWaitTimeoutRestoreSql());
    }

    /// <summary>
    /// Checks that a transaction run with a wait sets it first and puts it back after the action, also when the action fails, and the wrapped session never sees the option.
    /// </summary>
    [Fact]
    public async Task WaitIsSetBeforeTheActionAndPutBackAfterIt()
    {
        RecordingDbSession recording = new();
        await using QuerySession session = new(recording, MySqlDialect.Instance);
        TransactionOptions options = new() { LockWaitTimeoutMs = 20000 };

        await session.RunInTransactionAsync(ct => session.ExecuteAsync("UPDATE a SET b = 1", cancellationToken: ct), options);
        Assert.Equal(["SET SESSION innodb_lock_wait_timeout = 20", "UPDATE a SET b = 1", "SET SESSION innodb_lock_wait_timeout = DEFAULT"], recording.Sql);
        Assert.Equal([(uint?)null], recording.LockWaits);

        recording.Sql.Clear();
        await Assert.ThrowsAsync<InvalidOperationException>(() => session.RunInTransactionAsync(_ => throw new InvalidOperationException("fails"), options));
        Assert.Equal(["SET SESSION innodb_lock_wait_timeout = 20", "SET SESSION innodb_lock_wait_timeout = DEFAULT"], recording.Sql);

        //su PostgreSQL l'attesa finisce con la transazione, quindi non ho niente da rimettere
        RecordingDbSession postgres = new();
        await using QuerySession postgresSession = new(postgres, PostgreSqlDialect.Instance);
        await postgresSession.RunInTransactionAsync(_ => Task.CompletedTask, options);
        Assert.Equal(["SET LOCAL lock_timeout = 20000"], postgres.Sql);
    }

    /// <summary>
    /// Checks that a database without the wait refuses it before beginning the transaction, and an option without a wait leaves the transaction as it is.
    /// </summary>
    [Fact]
    public async Task DatabaseWithoutTheWaitRefusesItBeforeBeginning()
    {
        RecordingDbSession recording = new();
        await using QuerySession session = new(recording, SqliteDialect.Instance);
        await Assert.ThrowsAsync<NotSupportedException>(() => session.RunInTransactionAsync(_ => Task.CompletedTask, new TransactionOptions { LockWaitTimeoutMs = 500 }));
        await Assert.ThrowsAsync<NotSupportedException>(() => session.BeginTransactionAsync(new TransactionOptions { LockWaitTimeoutMs = 500 }));
        Assert.Equal(0, recording.TransactionCount);
        Assert.False(recording.InTransaction);
        Assert.Empty(recording.Sql);

        await session.RunInTransactionAsync(_ => Task.CompletedTask, new TransactionOptions { IsolationLevel = IsolationLevel.Serializable });
        Assert.Equal(1, recording.TransactionCount);
    }

    /// <summary>
    /// Checks that a transaction begun by hand with a wait sets it at once and puts it back at the commit or at the rollback, and one left open is rolled back, with the wait put back, when the session is disposed.
    /// </summary>
    [Fact]
    public async Task WaitOfATransactionBegunByHandIsPutBackWhenItEnds()
    {
        RecordingDbSession recording = new();
        QuerySession session = new(recording, MySqlDialect.Instance);
        TransactionOptions options = new() { LockWaitTimeoutMs = 3000 };

        await session.BeginTransactionAsync(options);
        Assert.Equal(["SET SESSION innodb_lock_wait_timeout = 3"], recording.Sql);
        Assert.Equal([(uint?)null], recording.LockWaits);
        await session.CommitTransactionAsync();
        Assert.Equal("SET SESSION innodb_lock_wait_timeout = DEFAULT", recording.Sql[^1]);

        recording.Sql.Clear();
        await session.BeginTransactionAsync(options);
        await session.RollbackTransactionAsync();
        Assert.Equal(["SET SESSION innodb_lock_wait_timeout = 3", "SET SESSION innodb_lock_wait_timeout = DEFAULT"], recording.Sql);

        recording.Sql.Clear();
        await session.BeginTransactionAsync(options);
        await session.DisposeAsync();
        Assert.Equal(["SET SESSION innodb_lock_wait_timeout = 3", "SET SESSION innodb_lock_wait_timeout = DEFAULT"], recording.Sql);
        Assert.False(recording.InTransaction);
    }

    /// <summary>
    /// Checks that a transaction already open keeps its wait: an action with a wait joins it only if the session began it with the same one, and anything else is refused before the action runs.
    /// </summary>
    [Fact]
    public async Task OpenTransactionKeepsItsWait()
    {
        bool isRun = false;
        Task MarkAsync(CancellationToken cancellationToken)
        {
            isRun = true;
            return Task.CompletedTask;
        }
        RecordingDbSession recording = new();
        await using QuerySession session = new(recording, MySqlDialect.Instance);
        TransactionOptions options = new() { LockWaitTimeoutMs = 3000 };

        //una transazione senza attesa, o con un'altra, non cambia
        await session.BeginTransactionAsync();
        await Assert.ThrowsAsync<InvalidOperationException>(() => session.RunInTransactionAsync(MarkAsync, options));
        await session.RollbackTransactionAsync();
        await session.BeginTransactionAsync(new TransactionOptions { LockWaitTimeoutMs = 5000 });
        await Assert.ThrowsAsync<InvalidOperationException>(() => session.RunInTransactionAsync(MarkAsync, options, (exception, ct) => Task.FromResult(false)));
        Assert.False(isRun);
        await session.RollbackTransactionAsync();

        //con la stessa attesa mi unisco, senza rimetterla: la rimette chi ha aperto la transazione
        recording.Sql.Clear();
        await session.BeginTransactionAsync(options);
        await session.RunInTransactionAsync(MarkAsync, options);
        Assert.True(isRun);
        Assert.Equal(["SET SESSION innodb_lock_wait_timeout = 3"], recording.Sql);
        await session.CommitTransactionAsync();
        Assert.Equal(2, recording.Sql.Count);
    }

    /// <summary>
    /// Checks that a transaction lost without a commit or a rollback, as with a broken connection, does not leave its wait to the next one: an action with the same wait does not join it.
    /// </summary>
    [Fact]
    public async Task LostTransactionDoesNotLeaveItsWaitToTheNextOne()
    {
        RecordingDbSession recording = new();
        await using QuerySession session = new(recording, MySqlDialect.Instance);
        TransactionOptions options = new() { LockWaitTimeoutMs = 3000 };
        await session.BeginTransactionAsync(options);

        //chiudo la transazione sotto la query session, come quando cade la connessione
        await recording.RollbackTransactionAsync();
        await session.BeginTransactionAsync();
        await Assert.ThrowsAsync<InvalidOperationException>(() => session.RunInTransactionAsync(_ => Task.CompletedTask, options));
    }

    /// <summary>
    /// Checks that a session that cannot begin a transaction (the one of the caller is over) refuses the wait instead of setting it on the connection without a transaction.
    /// </summary>
    [Fact]
    public async Task SessionThatCannotBeginRefusesTheWait()
    {
        RecordingDbSession recording = new() { CanBeginTransactions = false };
        await using QuerySession session = new(recording, MySqlDialect.Instance);
        await Assert.ThrowsAsync<InvalidOperationException>(() => session.RunInTransactionAsync(_ => Task.CompletedTask, new TransactionOptions { LockWaitTimeoutMs = 3000 }));
        Assert.Empty(recording.Sql);
    }
}
