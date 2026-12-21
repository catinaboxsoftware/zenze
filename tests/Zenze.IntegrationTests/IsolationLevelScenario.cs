using System;
using System.Data;
using System.Data.Common;
using System.Threading;
using System.Threading.Tasks;
using Xunit;
using Zenze.Ado;

namespace Zenze.IntegrationTests;

/// <summary>
/// Opens transactions with an isolation level and joins them, in the same way on every database
/// </summary>
public static class IsolationLevelScenario
{
    /// <summary>
    /// Checks which transactions an action with a level joins, on a connection of the session, on one of the caller and on one with a transaction manager: the same level is joined, another one is refused before the action runs
    /// </summary>
    /// <param name="source">The data source of the database</param>
    public static async Task RunJoinsAsync(DbDataSource source)
    {
        await using DbSession session = new(source);
        bool isRun = false;
        Task MarkAsync(CancellationToken cancellationToken)
        {
            isRun = true;
            return Task.CompletedTask;
        }
        async Task AssertJoinsAsync(DbSession joining, IsolationLevel isolationLevel)
        {
            isRun = false;
            await joining.RunInTransactionAsync(MarkAsync, new TransactionOptions { IsolationLevel = isolationLevel });
            Assert.True(isRun);
            Assert.True(joining.InTransaction);
        }
        async Task AssertRefusesAsync(DbSession refusing, IsolationLevel isolationLevel)
        {
            //passo un gestore che assorbirebbe l'errore dell'azione, per verificare che il rifiuto arrivi prima e non passi da lui
            isRun = false;
            await Assert.ThrowsAsync<InvalidOperationException>(() => refusing.RunInTransactionAsync(MarkAsync, new TransactionOptions { IsolationLevel = isolationLevel }, (exception, ct) => Task.FromResult(false)));
            Assert.False(isRun);
        }

        //mi unisco con lo stesso livello o senza un livello, anche dove il driver ne dichiara un altro, e rifiuto un livello diverso
        await session.RunInTransactionAsync(async ct =>
        {
            await AssertJoinsAsync(session, IsolationLevel.ReadCommitted);
            await AssertJoinsAsync(session, IsolationLevel.Unspecified);
            await session.RunInTransactionAsync(MarkAsync, cancellationToken: ct);
            await AssertRefusesAsync(session, IsolationLevel.Serializable);
            await Assert.ThrowsAsync<InvalidOperationException>(() => session.BeginTransactionAsync(new TransactionOptions { IsolationLevel = IsolationLevel.ReadCommitted }, ct));
        }, new TransactionOptions { IsolationLevel = IsolationLevel.ReadCommitted });
        Assert.False(session.InTransaction);

        //verifico che una transazione aperta senza livello rifiuti un livello, anche dopo una che lo aveva
        await session.BeginTransactionAsync();
        await AssertRefusesAsync(session, IsolationLevel.ReadCommitted);
        await AssertJoinsAsync(session, IsolationLevel.Unspecified);
        await session.RollbackTransactionAsync();

        //verifico che un errore dell'azione annulli la transazione e passi dal gestore, come senza un livello
        await session.RunInTransactionAsync(_ => throw new InvalidOperationException("absorbed by the handler"), new TransactionOptions { IsolationLevel = IsolationLevel.Serializable }, (exception, ct) => Task.FromResult(false));
        Assert.False(session.InTransaction);

        //sulla connessione del chiamante uso il livello della sua transazione
        await using DbConnection connection = await source.OpenConnectionAsync();
        await using (DbTransaction transaction = await connection.BeginTransactionAsync(IsolationLevel.Serializable))
        {
            await using DbSession external = new(connection, transaction);
            await AssertJoinsAsync(external, IsolationLevel.Serializable);
            await AssertRefusesAsync(external, IsolationLevel.RepeatableRead);
            await Assert.ThrowsAsync<InvalidOperationException>(() => external.BeginTransactionAsync(new TransactionOptions { IsolationLevel = IsolationLevel.Serializable }));
        }

        //di una transazione del chiamante aperta senza livello prendo quello che dice il driver, se lo dice
        await using (DbTransaction transaction = await connection.BeginTransactionAsync())
        {
            await using DbSession external = new(connection, transaction);
            if (transaction.IsolationLevel == IsolationLevel.Unspecified) await AssertRefusesAsync(external, IsolationLevel.RepeatableRead);
            else await AssertJoinsAsync(external, transaction.IsolationLevel);
        }

        //senza una transazione del chiamante la sessione ne apre una sua sulla connessione, con il livello chiesto, e la conclude
        await using (DbSession external = new(connection))
        {
            isRun = false;
            await external.RunInTransactionAsync(async ct =>
            {
                Assert.True(external.InTransaction);
                await MarkAsync(ct);
            }, new TransactionOptions { IsolationLevel = IsolationLevel.Serializable });
            Assert.True(isRun);
            Assert.False(external.InTransaction);
            isRun = false;
            await external.RunInTransactionAsync(MarkAsync, new TransactionOptions { IsolationLevel = IsolationLevel.Unspecified });
            Assert.True(isRun);
            await external.BeginTransactionAsync(new TransactionOptions { IsolationLevel = IsolationLevel.ReadCommitted });
            await AssertRefusesAsync(external, IsolationLevel.Serializable);
            await external.RollbackTransactionAsync();
        }

        //verifico che il gestore delle transazioni riceva il livello, e che una transazione aperta dall'altra libreria valga come quella del chiamante
        TestTransactionManager manager = new(connection);
        await using (DbSession managed = new(connection, manager))
        {
            await managed.RunInTransactionAsync(async ct =>
            {
                Assert.Equal(IsolationLevel.RepeatableRead, manager.IsolationLevel);
                await AssertJoinsAsync(managed, IsolationLevel.RepeatableRead);
                await AssertRefusesAsync(managed, IsolationLevel.ReadCommitted);
            }, new TransactionOptions { IsolationLevel = IsolationLevel.RepeatableRead });
            Assert.False(managed.InTransaction);
            await manager.BeginAsync(new TransactionOptions { IsolationLevel = IsolationLevel.Serializable });
            await AssertJoinsAsync(managed, IsolationLevel.Serializable);
            await AssertRefusesAsync(managed, IsolationLevel.ReadCommitted);
            await manager.RollbackAsync();
        }
    }

    /// <summary>
    /// Reads a row twice in a transaction while another session changes it: with read committed the second read gives the new value, with repeatable read the old one, and a transaction without a level has the default again
    /// </summary>
    /// <param name="source">The data source of the database</param>
    /// <param name="isDefaultRepeatable">Whether a transaction without a level reads the same value twice on this database</param>
    public static async Task RunReadsAsync(DbDataSource source, bool isDefaultRepeatable)
    {
        await using DbSession session = new(source);
        await using DbSession other = new(source);
        await session.ExecuteAsync("DROP TABLE IF EXISTS isolation_items");
        await session.ExecuteAsync("CREATE TABLE isolation_items (id INT PRIMARY KEY, qty INT NOT NULL)");
        await session.ExecuteAsync("INSERT INTO isolation_items VALUES (1, 0)");
        async Task<int> CountChangesAsync()
        {
            int before = await session.GetScalarAsync<int>("SELECT qty FROM isolation_items");
            await other.ExecuteAsync("UPDATE isolation_items SET qty = qty + 1");
            return await session.GetScalarAsync<int>("SELECT qty FROM isolation_items") - before;
        }
        async Task AssertReadsAsync(int expected, IsolationLevel isolationLevel)
        {
            int changes = -1;
            await session.RunInTransactionAsync(async _ => changes = await CountChangesAsync(), new TransactionOptions { IsolationLevel = isolationLevel });
            Assert.Equal(expected, changes);
        }

        //alterno i livelli sulla stessa sessione: ognuno vale solo per la sua transazione
        await AssertReadsAsync(1, IsolationLevel.ReadCommitted);
        await AssertReadsAsync(isDefaultRepeatable ? 0 : 1, IsolationLevel.Unspecified);
        await AssertReadsAsync(0, IsolationLevel.RepeatableRead);
        await AssertReadsAsync(isDefaultRepeatable ? 0 : 1, IsolationLevel.Unspecified);

        //apro la transazione a mano, con lo stesso risultato
        await session.BeginTransactionAsync(new TransactionOptions { IsolationLevel = IsolationLevel.ReadCommitted });
        Assert.Equal(1, await CountChangesAsync());
        await session.CommitTransactionAsync();
        await session.ExecuteAsync("DROP TABLE isolation_items");
    }
}
