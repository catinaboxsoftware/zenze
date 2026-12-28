using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Threading.Tasks;
using Xunit;
using Zenze.Ado;
using Zenze.Orm;
using Zenze.Queries.Dialects;
using Zenze.Queries.Sessions;
using Zenze.TestFixtures;

namespace Zenze.IntegrationTests;

/// <summary>
/// Runs actions just before the commit, in the same way on every database
/// </summary>
public static class BeforeCommitScenario
{
    /// <summary>
    /// Checks the order of the actions before and after the commit, what they see and write, a failure that commits nothing and cannot be committed again,
    /// the transaction calls refused to an action, the queue dropped by a rollback, the nested and external transactions, the transaction manager
    /// and a hook that writes its log just before the commit, also for a write made by an action
    /// </summary>
    /// <param name="source">The data source of the database</param>
    /// <param name="dialect">The dialect of the database</param>
    /// <param name="createTemplateSql">The SQL that creates the table of the fixture crudder on this database</param>
    public static async Task RunAsync(DbDataSource source, SqlDialectBase dialect, string createTemplateSql)
    {
        await using QuerySession session = new(source, dialect);
        await using QuerySession check = new(source, dialect);
        await session.ExecuteAsync("DROP TABLE IF EXISTS commit_items");
        await session.ExecuteAsync("DROP TABLE IF EXISTS commit_log");
        await session.ExecuteAsync("CREATE TABLE commit_items (id INT PRIMARY KEY)");
        await session.ExecuteAsync("CREATE TABLE commit_log (note VARCHAR(50) NOT NULL)");
        Task<int> InsertAsync(QuerySession writer, int id) => writer.ExecuteAsync($"INSERT INTO commit_items VALUES ({id})");
        Task<long> CountAsync(QuerySession reader, int id) => reader.GetScalarAsync<long>($"SELECT COUNT(*) FROM commit_items WHERE id = {id}");
        List<string> log = [];
        Task LogAsync(string text)
        {
            log.Add(text);
            return Task.CompletedTask;
        }

        //eseguo le azioni in ordine prima del commit, anche quelle aggiunte da un'azione, poi quelle dopo il commit: le prime vedono le scritture e le loro scritture vengono confermate
        await session.RunInTransactionAsync(async ct =>
        {
            await InsertAsync(session, 1);
            await session.BeforeCommitAsync(async token =>
            {
                log.Add($"first {await CountAsync(session, 1)}");
                await InsertAsync(session, 2);
                await session.BeforeCommitAsync(_ => LogAsync("added"), token);
            }, ct);
            await session.BeforeCommitAsync(_ => LogAsync("second"), ct);
            await session.AfterCommitAsync(async _ => log.Add($"after {await CountAsync(check, 2)}"), ct);
            Assert.Empty(log);
        });
        Assert.Equal(["first 1", "second", "added", "after 1"], log);

        //un'azione che fallisce annulla tutto, scarta le azioni dopo il commit e passa dal gestore come un errore dell'azione
        log.Clear();
        Exception? handled = null;
        await session.RunInTransactionAsync(async ct =>
        {
            await InsertAsync(session, 3);
            await session.BeforeCommitAsync(_ => throw new TimeoutException("refused"), ct);
            await session.BeforeCommitAsync(_ => LogAsync("not run"), ct);
            await session.AfterCommitAsync(_ => LogAsync("dropped"), ct);
        }, (exception, _) =>
        {
            handled = exception;
            return Task.FromResult(false);
        });
        Assert.IsType<TimeoutException>(handled);
        Assert.False(session.InTransaction);
        Assert.Equal(0L, await CountAsync(check, 3));
        Assert.Empty(log);

        //con il commit a mano la transazione resta aperta per il rollback del chiamante
        await session.BeginTransactionAsync();
        await InsertAsync(session, 4);
        await session.BeforeCommitAsync(_ => throw new TimeoutException("refused"));
        await session.AfterCommitAsync(_ => LogAsync("dropped"));
        await Assert.ThrowsAsync<TimeoutException>(() => session.CommitTransactionAsync());
        Assert.True(session.InTransaction);
        await Assert.ThrowsAsync<InvalidOperationException>(() => session.CommitTransactionAsync());
        await session.RollbackTransactionAsync();
        Assert.Equal(0L, await CountAsync(check, 4));

        //verifico che un'azione non possa aprire, confermare o annullare la transazione di cui fa parte, e che il suo errore annulli tutto
        foreach (Func<Task> call in new Func<Task>[] { () => session.CommitTransactionAsync(), () => session.RollbackTransactionAsync(), () => session.BeginTransactionAsync() })
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() => session.RunInTransactionAsync(async ct =>
            {
                await InsertAsync(session, 7);
                await session.BeforeCommitAsync(_ => call(), ct);
            }));
            Assert.False(session.InTransaction);
            Assert.Equal(0L, await CountAsync(check, 7));
        }

        //un rollback scarta le azioni del commit ed esegue quelle dopo il rollback, tutte anche se una fallisce; un commit scarta quelle dopo il rollback; senza transazione l'azione prima del commit gira subito, quella dopo il rollback mai
        await session.BeginTransactionAsync();
        await session.BeforeCommitAsync(_ => LogAsync("rolled back"));
        await session.AfterCommitAsync(_ => LogAsync("rolled back"));
        await session.AfterRollbackAsync(_ => throw new TimeoutException("after the rollback"));
        await session.AfterRollbackAsync(_ => LogAsync("after rollback"));
        await Assert.ThrowsAsync<TimeoutException>(() => session.RollbackTransactionAsync());
        Assert.False(session.InTransaction);
        await session.RunInTransactionAsync(ct => session.AfterRollbackAsync(_ => LogAsync("committed"), ct));
        await session.BeforeCommitAsync(_ => LogAsync("at once"));
        await session.AfterRollbackAsync(_ => LogAsync("never"));
        Assert.Equal(["after rollback", "at once"], log);

        //un'azione dopo il rollback non può aprire una transazione, e la chiusura della sessione, anche sincrona, scarta le azioni
        await session.BeginTransactionAsync();
        await session.AfterRollbackAsync(ct => session.BeginTransactionAsync(ct));
        await Assert.ThrowsAsync<InvalidOperationException>(() => session.RollbackTransactionAsync());
        Assert.False(session.InTransaction);
        QuerySession closed = new(source, dialect);
        await closed.BeginTransactionAsync();
        await closed.AfterRollbackAsync(_ => LogAsync("closed"));
        closed.Dispose();
        Assert.Equal(["after rollback", "at once"], log);

        //in RunInTransactionAsync l'errore di un'azione dopo il rollback non nasconde quello che ha causato il rollback
        await Assert.ThrowsAsync<TimeoutException>(() => session.RunInTransactionAsync(async ct =>
        {
            await session.AfterRollbackAsync(_ => throw new InvalidOperationException("after the rollback"), ct);
            throw new TimeoutException("cause");
        }));

        //una transazione annidata rimanda le sue azioni al commit di quella esterna
        log.Clear();
        await session.RunInTransactionAsync(async ct =>
        {
            await session.RunInTransactionAsync(token => session.BeforeCommitAsync(_ => LogAsync("inner"), token), cancellationToken: ct);
            Assert.Empty(log);
        });
        Assert.Equal(["inner"], log);

        //nella transazione del chiamante rifiuto l'azione, anche quando mi unisco a lei, perché il commit è suo; senza transazione la eseguo subito
        await using DbConnection connection = await source.OpenConnectionAsync();
        await using (DbTransaction transaction = await connection.BeginTransactionAsync())
        {
            await using DbSession external = new(connection, transaction);
            await Assert.ThrowsAsync<InvalidOperationException>(() => external.BeforeCommitAsync(_ => LogAsync("refused")));
            await Assert.ThrowsAsync<InvalidOperationException>(() => external.RunInTransactionAsync(ct => external.BeforeCommitAsync(_ => LogAsync("refused"), ct)));
            await Assert.ThrowsAsync<InvalidOperationException>(() => external.AfterRollbackAsync(_ => LogAsync("refused")));
            await transaction.RollbackAsync();
        }
        await using (DbSession external = new(connection, (DbTransaction?)null))
        {
            await external.BeforeCommitAsync(_ => LogAsync("external at once"));
        }
        Assert.Equal(["inner", "external at once"], log);

        //con il gestore delle transazioni eseguo le azioni nella transazione che ho aperto io, e rifiuto quelle nella transazione dell'altra libreria
        TestTransactionManager manager = new(connection);
        await using (QuerySession managed = new(new DbSession(connection, manager), dialect))
        {
            await managed.RunInTransactionAsync(async ct =>
            {
                await InsertAsync(managed, 5);
                await managed.BeforeCommitAsync(token => InsertAsync(managed, 6), ct);
            });
            Assert.Equal(1L, await CountAsync(check, 6));

            //un errore prima del commit annulla la transazione tramite il gestore
            await Assert.ThrowsAsync<TimeoutException>(() => managed.RunInTransactionAsync(async ct =>
            {
                await InsertAsync(managed, 8);
                await managed.BeforeCommitAsync(_ => throw new TimeoutException("refused"), ct);
            }));
            Assert.Null(manager.Current);
            Assert.Equal(0L, await CountAsync(check, 8));

            //anche con il gestore eseguo le azioni dopo il rollback
            bool isRolledBack = false;
            await managed.RunInTransactionAsync(async ct =>
            {
                await managed.AfterRollbackAsync(_ =>
                {
                    isRolledBack = true;
                    return Task.CompletedTask;
                }, ct);
                throw new TimeoutException("rolled back");
            }, (exception, ct) => Task.FromResult(false));
            Assert.True(isRolledBack);
            await manager.BeginAsync(new TransactionOptions());
            await Assert.ThrowsAsync<InvalidOperationException>(() => managed.BeforeCommitAsync(_ => LogAsync("refused")));
            await manager.RollbackAsync();
        }

        //un hook raccoglie le scritture della transazione e le scrive insieme prima del commit, anche quelle fatte da un'azione prima del commit
        await session.ExecuteAsync("DROP TABLE IF EXISTS template");
        await session.ExecuteAsync(createTemplateSql);
        FixtureCrudder crudder = new CrudderFactory(session, hooks: [new PendingChangesHook()]).Create<FixtureCrudder>();
        await session.RunInTransactionAsync(async ct =>
        {
            await crudder.InsertManyAsync([new FixtureEntity { Name = "a", CreatedAt = new DateTime(2026, 1, 1) }, new FixtureEntity { Name = "b", CreatedAt = new DateTime(2026, 1, 1) }], ct);
            Assert.Equal(0L, await session.GetScalarAsync<long>("SELECT COUNT(*) FROM commit_log", cancellationToken: ct));
        });
        Assert.Equal(["Insert 1", "Insert 2"], await check.GetRowsAsync("SELECT note FROM commit_log ORDER BY note", reader => reader.GetString(0)));
        await session.RunInTransactionAsync(ct => session.BeforeCommitAsync(token => crudder.InsertAsync(new FixtureEntity { Name = "c", CreatedAt = new DateTime(2026, 1, 1) }, token), ct));
        Assert.Equal(3L, await check.GetScalarAsync<long>("SELECT COUNT(*) FROM commit_log"));

        //dopo un rollback l'hook dimentica le scritture annullate e scrive di nuovo il log al commit successivo
        await Assert.ThrowsAsync<TimeoutException>(() => session.RunInTransactionAsync(async ct =>
        {
            await crudder.InsertAsync(new FixtureEntity { Name = "d", CreatedAt = new DateTime(2026, 1, 1) }, ct);
            throw new TimeoutException("rolled back");
        }));
        await crudder.InsertAsync(new FixtureEntity { Name = "e", CreatedAt = new DateTime(2026, 1, 1) });
        Assert.Equal(4L, await check.GetScalarAsync<long>("SELECT COUNT(*) FROM commit_log"));
        Assert.Equal(0L, await check.GetScalarAsync<long>("SELECT COUNT(*) FROM template WHERE name = 'd'"));
        await session.ExecuteAsync("DROP TABLE template");
        await session.ExecuteAsync("DROP TABLE commit_items");
        await session.ExecuteAsync("DROP TABLE commit_log");
    }
}
