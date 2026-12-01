using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Xunit;
using Zenze.Orm;
using Zenze.Queries;
using Zenze.Queries.Predicates;
using Zenze.TestFixtures;

namespace Zenze.IntegrationTests;

/// <summary>
/// Runs the Ignore variants of the crudder on a template table whose name is unique, the same on every database: the duplicate rows are skipped
/// without reading them back nor running the hooks, the other rows are written
/// </summary>
public static class IgnoreScenario
{
    /// <summary>
    /// Inserts, inserts more, bulk inserts, updates and deletes with the Ignore variants, and checks the rows written
    /// </summary>
    /// <param name="session">The session, on a database with an empty template table whose name column is unique</param>
    /// <param name="canUpdateIgnore">Whether the crudder can update skipping the refused rows; otherwise UpdateIgnoreAsync must throw</param>
    /// <param name="canDeleteIgnore">Whether the crudder can delete skipping the refused rows; otherwise the delete Ignore methods must throw</param>
    /// <returns>The task</returns>
    public static async Task RunAsync(QuerySession session, bool canUpdateIgnore, bool canDeleteIgnore)
    {
        RecordingHook hook = new();
        FixtureCrudder crudder = new CrudderFactory(session, [hook]).Create<FixtureCrudder>();
        DateTime createdAt = new(2026, 1, 1);

        //inserisco una riga, poi una con la stessa chiave primaria, che viene saltata senza rileggerla né eseguire gli hook
        FixtureEntity first = new() { Name = "a", CreatedAt = createdAt };
        Assert.Equal(1, await crudder.InsertIgnoreAsync(first));
        FixtureEntity duplicate = new() { Id = first.Id, Name = "b", CreatedAt = createdAt };
        Assert.Equal(0, await crudder.InsertIgnoreAsync(duplicate));
        Assert.Equal(("b", default(DateTime)), (duplicate.Name, duplicate.UpdatedAt));
        Assert.Single(hook.Changes);

        //inserisco più righe, saltando quella con il nome già usato e rileggendo l'altra
        List<FixtureEntity> many = [new() { Name = "a", CreatedAt = createdAt }, new() { Name = "c", CreatedAt = createdAt }];
        Assert.Equal(1, await crudder.InsertManyIgnoreAsync(many));
        Assert.Equal(0, many[0].Id);
        Assert.NotEqual(0, many[1].Id);
        Assert.Equal(2, hook.Changes.Count);

        //inserisco più righe con un INSERT solo, dove la riga duplicata viene saltata e l'altra scritta
        Assert.Equal(1, await crudder.BulkInsertIgnoreAsync([new FixtureEntity { Name = "c", CreatedAt = createdAt }, new FixtureEntity { Name = "d", CreatedAt = createdAt }]));

        //aggiorno con un nome già usato: la riga viene saltata dove il database lo permette, altrimenti il metodo è rifiutato
        FixtureEntity renamed = many[1];
        renamed.Name = "a";
        FixtureCrudder plain = new CrudderFactory(session).Create<FixtureCrudder>();
        if (canUpdateIgnore)
        {
            //senza hook l'update non apre una transazione: la riga saltata va riconosciuta anche così, e un crudder con hook non li esegue
            Assert.Equal(0, await plain.UpdateIgnoreAsync(renamed));
            Assert.Equal(0, await crudder.UpdateIgnoreAsync(renamed));
            Assert.Equal(2, hook.Changes.Count);
        }
        else
        {
            await Assert.ThrowsAsync<NotSupportedException>(() => crudder.UpdateIgnoreAsync(renamed));
            await Assert.ThrowsAsync<NotSupportedException>(() => plain.UpdateManyIgnoreAsync([]));
        }
        renamed.Name = "e";
        Assert.Equal(1, canUpdateIgnore ? await crudder.UpdateManyIgnoreAsync([renamed]) : await crudder.UpdateManyAsync([renamed]));

        //restano le righe a, d ed e
        Assert.Equal(3L, await crudder.CountWhereAsync());
        Assert.Equal(1L, await crudder.CountWhereAsync(crudder.Table.Name.EqualTo("e")));

        //cancello con le varianti Ignore dove il database le ha, e cancello tutto con DeleteAll, altrimenti le varianti Ignore sono rifiutate
        if (canDeleteIgnore)
        {
            Assert.Equal(1, await plain.DeleteIgnoreAsync(renamed));
            Assert.Equal(1, await crudder.DeleteWhereIgnoreAsync(crudder.Table.Name.EqualTo("d")));
            Assert.Equal(1, await crudder.DeleteAllIgnoreAsync());
        }
        else
        {
            await Assert.ThrowsAsync<NotSupportedException>(() => crudder.DeleteIgnoreAsync(renamed));
            await Assert.ThrowsAsync<NotSupportedException>(() => crudder.DeleteWhereIgnoreAsync(crudder.Table.Name.EqualTo("d")));
            await Assert.ThrowsAsync<NotSupportedException>(() => crudder.DeleteAllIgnoreAsync());
            Assert.Equal(1, await plain.DeleteAsync(renamed));
        }
        long left = canDeleteIgnore ? 0 : 2;
        Assert.Equal(left, await crudder.CountWhereAsync());
        Assert.Equal((int)left, await crudder.DeleteAllAsync());
        Assert.Equal(0, await crudder.DeleteAllAsync());
        Assert.Equal(0L, await crudder.CountWhereAsync());

        //cancello più entity in una transazione, con e senza Ignore, e il resto con le righe rimaste
        List<FixtureEntity> more = [new() { Name = "p", CreatedAt = createdAt }, new() { Name = "q", CreatedAt = createdAt }, new() { Name = "r", CreatedAt = createdAt }];
        Assert.Equal(3, await crudder.InsertManyAsync(more));
        Assert.Equal(2, await crudder.DeleteManyAsync(more.GetRange(0, 2)));
        if (canDeleteIgnore)
        {
            Assert.Equal(1, await crudder.DeleteManyIgnoreAsync(more.GetRange(2, 1)));
        }
        else
        {
            await Assert.ThrowsAsync<NotSupportedException>(() => crudder.DeleteManyIgnoreAsync(more.GetRange(2, 1)));
            Assert.Equal(1, await crudder.DeleteManyAsync(more.GetRange(2, 1)));
        }
        Assert.Equal(0L, await crudder.CountWhereAsync());
    }

    /// <summary>
    /// Deletes every row of a parent table with DELETE IGNORE, where a foreign key protects one row: that row is skipped and not counted, the other is deleted
    /// </summary>
    /// <param name="session">The session, on a MySQL or MariaDB database</param>
    /// <returns>The task</returns>
    public static async Task RunForeignKeyAsync(QuerySession session)
    {
        await session.ExecuteAsync("DROP TABLE IF EXISTS fk_child");
        await session.ExecuteAsync("DROP TABLE IF EXISTS fk_parent");
        await session.ExecuteAsync("CREATE TABLE fk_parent (id INT PRIMARY KEY)");
        await session.ExecuteAsync("CREATE TABLE fk_child (id INT PRIMARY KEY, parent_id INT NOT NULL, FOREIGN KEY (parent_id) REFERENCES fk_parent (id))");
        await session.ExecuteAsync("INSERT INTO fk_parent (id) VALUES (1), (2)");
        await session.ExecuteAsync("INSERT INTO fk_child (id, parent_id) VALUES (1, 1)");

        //senza Ignore la riga protetta fa fallire la cancellazione, con Ignore viene saltata e non conta tra le righe cancellate
        await Assert.ThrowsAnyAsync<Exception>(() => session.ExecuteAsync(new DeleteQuery().From("fk_parent").WithoutWhere()));
        Assert.Equal(1, await session.ExecuteAsync(new DeleteQuery().From("fk_parent").WithoutWhere().Ignore()));
        Assert.Equal(1L, await session.GetScalarAsync<long>("SELECT COUNT(*) FROM fk_parent"));
        await session.ExecuteAsync("DROP TABLE fk_child");
        await session.ExecuteAsync("DROP TABLE fk_parent");
    }
}
