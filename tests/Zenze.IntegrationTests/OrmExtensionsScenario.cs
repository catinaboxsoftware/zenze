using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Xunit;
using Zenze.Orm;
using Zenze.Orm.MySql;
using Zenze.Orm.PostgreSql;
using Zenze.Queries;
using Zenze.Queries.Predicates;
using Zenze.TestFixtures;

namespace Zenze.IntegrationTests;

/// <summary>
/// Runs the crudder extensions of the provider packages (Zenze.Orm.MySql, Zenze.Orm.Sqlite, Zenze.Orm.PostgreSql) on the template table whose name is unique, empty at the start
/// </summary>
public static class OrmExtensionsScenario
{
    private static readonly DateTime CreatedAt = new(2026, 1, 1);

    /// <summary>
    /// Updates and deletes with the Ignore extensions of MySQL and MariaDB: a duplicate name is skipped, the other rows are written
    /// </summary>
    /// <param name="session">The session, on MySQL or MariaDB</param>
    /// <returns>The task</returns>
    public static async Task RunMySqlAsync(QuerySession session)
    {
        FixtureCrudder crudder = new CrudderFactory(session).Create<FixtureCrudder>();
        List<FixtureEntity> rows = [new() { Name = "a", CreatedAt = CreatedAt }, new() { Name = "b", CreatedAt = CreatedAt }, new() { Name = "c", CreatedAt = CreatedAt }, new() { Name = "d", CreatedAt = CreatedAt }];
        Assert.Equal(4, await crudder.InsertManyAsync(rows));

        //MariaDB non conta le righe saltate da UPDATE IGNORE e il crudder le rifiuta, MySQL le salta
        rows[1].Name = "a";
        if (session.Dialect.CanCountIgnoredUpdates)
        {
            Assert.Equal(0, await crudder.UpdateIgnoreAsync(rows[1]));
            rows[1].Name = "a";
            Assert.Equal(0, await crudder.UpdateManyIgnoreAsync([rows[1]]));
            rows[1].Name = "e";
            Assert.Equal(1, await crudder.UpdateIgnoreAsync(rows[1]));
            rows[2].Name = "f";
            Assert.Equal(1, await crudder.UpdateManyIgnoreAsync([rows[2]]));
        }
        else
        {
            await Assert.ThrowsAsync<NotSupportedException>(() => crudder.UpdateIgnoreAsync(rows[1]));
            await Assert.ThrowsAsync<NotSupportedException>(() => crudder.UpdateManyIgnoreAsync([rows[1]]));
        }

        Assert.Equal(1, await crudder.DeleteIgnoreAsync(rows[0]));
        Assert.Equal(1, await crudder.DeleteManyIgnoreAsync([rows[1]]));
        Assert.Equal(1, await crudder.DeleteWhereIgnoreAsync(crudder.Table.Name.EqualTo("d")));
        Assert.Equal(1, await crudder.DeleteAllIgnoreAsync());
        Assert.Equal(0L, await crudder.CountWhereAsync());
    }

    /// <summary>
    /// Loads rows with BulkCopyAsync: different sets of columns, an auto-increment key at 0, the same transaction as the other writes, a rollback, and the refusals
    /// </summary>
    /// <param name="session">The session, on PostgreSQL</param>
    /// <returns>The task</returns>
    public static async Task RunPostgreSqlAsync(QuerySession session)
    {
        FixtureCrudder crudder = new CrudderFactory(session).Create<FixtureCrudder>();
        Assert.Equal(0, await crudder.BulkCopyAsync([]));

        //due insiemi di colonne: con le note e senza, e la chiave a 0 lasciata al database
        List<FixtureEntity> rows = [new() { Name = "a", CreatedAt = CreatedAt }, new() { Name = "b", Notes = "n", CreatedAt = CreatedAt }, new() { Id = 0, Name = "c", CreatedAt = CreatedAt }];
        Assert.Equal(3, await crudder.BulkCopyAsync(rows));
        Assert.Equal(3L, await crudder.CountWhereAsync());
        Assert.Equal(1L, await crudder.CountWhereAsync(crudder.Table.Notes.EqualTo("n")));
        Assert.All(rows, row => Assert.False(row.IsColumnChanged(crudder.Table.Name)));

        //con un valore nullo scritto e dentro una transazione annullata
        await session.BeginTransactionAsync();
        FixtureEntity withNull = new() { Name = "d", Notes = null, CreatedAt = CreatedAt };
        Assert.Equal(1, await crudder.BulkCopyAsync([withNull]));
        await session.RollbackTransactionAsync();
        Assert.Equal(3L, await crudder.CountWhereAsync());

        //un nome duplicato fa fallire il caricamento, che non scrive nulla
        await Assert.ThrowsAnyAsync<Exception>(() => crudder.BulkCopyAsync([new FixtureEntity { Name = "e", CreatedAt = CreatedAt }, new FixtureEntity { Name = "a", CreatedAt = CreatedAt }]));
        Assert.Equal(3L, await crudder.CountWhereAsync());

        //senza colonne impostate il caricamento è rifiutato
        await Assert.ThrowsAsync<InvalidOperationException>(() => crudder.BulkCopyAsync([new FixtureEntity()]));
        Assert.Equal(3, await crudder.DeleteAllAsync());
    }
}
