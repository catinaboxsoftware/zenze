using System;
using System.Data.Common;
using System.Diagnostics;
using System.Globalization;
using System.Threading.Tasks;
using Xunit;
using Zenze.Ado;
using Zenze.Queries.Dialects;
using Zenze.Queries.Sessions;

namespace Zenze.IntegrationTests;

/// <summary>
/// Sets the wait for a lock of a transaction, in the same way on every database that has one
/// </summary>
public static class LockWaitScenario
{
    /// <summary>
    /// Checks that the wait reaches the server for the transaction and is put back when it ends (also for the next session on the pooled connection), that a transaction already open keeps its wait,
    /// and that a lock held by another transaction ends in an error after the wait asked for, not after the one of the server
    /// </summary>
    /// <param name="source">The data source of the database</param>
    /// <param name="dialect">The dialect of the database</param>
    /// <param name="readWaitSql">The query that reads the wait of the connection, as the server keeps it</param>
    /// <param name="waitInside">What the query reads inside a transaction with a wait of one second</param>
    public static async Task RunAsync(DbDataSource source, SqlDialectBase dialect, string readWaitSql, string waitInside)
    {
        await using QuerySession holder = new(source, dialect);
        await holder.ExecuteAsync("DROP TABLE IF EXISTS lock_items");
        await holder.ExecuteAsync("CREATE TABLE lock_items (id INT PRIMARY KEY, amount INT NOT NULL)");
        await holder.ExecuteAsync("INSERT INTO lock_items VALUES (1, 0)");
        TransactionOptions options = new() { LockWaitTimeoutMs = 1000 };

        await using QuerySession session = new(source, dialect);
        async Task<string> ReadWaitAsync(QuerySession reader) => Convert.ToString(await reader.GetScalarAsync<object>(readWaitSql), CultureInfo.InvariantCulture) ?? "";
        string defaultWait = await ReadWaitAsync(session);
        Assert.NotEqual(waitInside, defaultWait);

        //dentro la transazione il server ha l'attesa chiesta, e finita la transazione quella di prima
        string inside = "";
        await session.RunInTransactionAsync(async ct => inside = await ReadWaitAsync(session), options);
        Assert.Equal(waitInside, inside);
        Assert.Equal(defaultWait, await ReadWaitAsync(session));

        //l'attesa senza limite è accettata dal server, che la rimette come le altre
        await session.RunInTransactionAsync(_ => Task.CompletedTask, new TransactionOptions { LockWaitTimeoutMs = TransactionOptions.INFINITE_LOCK_WAIT });
        Assert.Equal(defaultWait, await ReadWaitAsync(session));

        //lo stesso per una transazione aperta a mano, e un'azione con la stessa attesa vi si unisce, mentre un'altra attesa o nessuna è rifiutata
        await session.BeginTransactionAsync(options);
        Assert.Equal(waitInside, await ReadWaitAsync(session));
        await session.RunInTransactionAsync(async ct => inside = await ReadWaitAsync(session), options);
        Assert.Equal(waitInside, inside);
        await Assert.ThrowsAsync<InvalidOperationException>(() => session.RunInTransactionAsync(_ => Task.CompletedTask, new TransactionOptions { LockWaitTimeoutMs = 2000 }));
        await session.CommitTransactionAsync();
        Assert.Equal(defaultWait, await ReadWaitAsync(session));
        await session.BeginTransactionAsync();
        await Assert.ThrowsAsync<InvalidOperationException>(() => session.RunInTransactionAsync(_ => Task.CompletedTask, options));
        await session.RollbackTransactionAsync();

        //con una riga bloccata da un'altra transazione l'errore arriva dopo l'attesa chiesta, che è più breve di quella del server, e l'attesa viene rimessa anche dopo l'errore
        await holder.BeginTransactionAsync();
        await holder.ExecuteAsync("UPDATE lock_items SET amount = 1 WHERE id = 1");
        Stopwatch stopwatch = Stopwatch.StartNew();
        await Assert.ThrowsAnyAsync<DbException>(() => session.RunInTransactionAsync(ct => session.ExecuteAsync("UPDATE lock_items SET amount = 2 WHERE id = 1", cancellationToken: ct), options));
        stopwatch.Stop();
        await holder.RollbackTransactionAsync();
        Assert.InRange(stopwatch.Elapsed, TimeSpan.FromMilliseconds(800), TimeSpan.FromSeconds(20));
        Assert.False(session.InTransaction);
        Assert.Equal(defaultWait, await ReadWaitAsync(session));
        Assert.Equal(0, await session.GetScalarAsync<int>("SELECT amount FROM lock_items WHERE id = 1"));

        //la connessione torna al pool senza l'attesa: la sessione che la riprende ha quella del server
        await session.RunInTransactionAsync(_ => Task.CompletedTask, options);
        await session.DisposeAsync();
        await using QuerySession next = new(source, dialect);
        Assert.Equal(defaultWait, await ReadWaitAsync(next));

        //una transazione lasciata aperta con l'attesa viene annullata alla chiusura della sessione, che rimette l'attesa
        QuerySession leaving = new(source, dialect);
        await leaving.BeginTransactionAsync(options);
        await leaving.DisposeAsync();
        await using QuerySession afterLeaving = new(source, dialect);
        Assert.Equal(defaultWait, await ReadWaitAsync(afterLeaving));

        //le sessioni senza dialetto, come DbSession, rifiutano l'attesa invece di ignorarla
        await using DbSession plain = new(source);
        await Assert.ThrowsAsync<NotSupportedException>(() => plain.BeginTransactionAsync(options));
        await Assert.ThrowsAsync<NotSupportedException>(() => plain.RunInTransactionAsync(_ => Task.CompletedTask, options));
    }

    /// <summary>
    /// Checks that a database without the wait refuses it, before beginning the transaction, through a query session and through a plain one
    /// </summary>
    /// <param name="source">The data source of the database</param>
    /// <param name="dialect">The dialect of the database</param>
    public static async Task RunRefusedAsync(DbDataSource source, SqlDialectBase dialect)
    {
        TransactionOptions options = new() { LockWaitTimeoutMs = 1000 };
        await using QuerySession session = new(source, dialect);
        await Assert.ThrowsAsync<NotSupportedException>(() => session.RunInTransactionAsync(_ => Task.CompletedTask, options));
        await Assert.ThrowsAsync<NotSupportedException>(() => session.BeginTransactionAsync(options));
        Assert.False(session.InTransaction);
        await using DbSession plain = new(source);
        await Assert.ThrowsAsync<NotSupportedException>(() => plain.BeginTransactionAsync(options));
    }
}
