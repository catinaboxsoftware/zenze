using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Linq;
using System.Threading.Tasks;
using Xunit;
using Zenze.Orm;
using Zenze.Orm.MySql;
using Zenze.Orm.PostgreSql;
using Zenze.Queries.Predicates;
using Zenze.Queries.Sessions;
using Zenze.TestFixtures;

namespace Zenze.IntegrationTests;

/// <summary>
/// Runs the crudder extensions of the provider packages (Zenze.Orm.MySql, Zenze.Orm.Sqlite, Zenze.Orm.PostgreSql, Zenze.Orm.PostgreSql.Npgsql) on the template table whose name is unique, empty at the start
/// </summary>
public static class OrmExtensionsScenario
{
    /// <summary>
    /// Holds the creation date of the rows of the scenario
    /// </summary>
    private static readonly DateTime _createdAt = new(2026, 1, 1);

    /// <summary>
    /// Updates and deletes with the Ignore extensions of MySQL and MariaDB: a duplicate name is skipped, the other rows are written
    /// </summary>
    /// <param name="session">The session, on MySQL or MariaDB</param>
    /// <returns>The task</returns>
    public static async Task RunMySqlAsync(QuerySession session)
    {
        FixtureCrudder crudder = new CrudderFactory(session).Create<FixtureCrudder>();
        List<FixtureEntity> rows = [new() { Name = "a", CreatedAt = _createdAt }, new() { Name = "b", CreatedAt = _createdAt }, new() { Name = "c", CreatedAt = _createdAt }, new() { Name = "d", CreatedAt = _createdAt }];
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
        Assert.Equal(0L, await crudder.CountAsync());
    }

    /// <summary>
    /// Inserts rows with the bulk writes of PostgreSQL, BulkCopyAsync and BulkInsertUnnestAsync, which behave in the same way, then more rows than the parameters of a statement allow
    /// </summary>
    /// <param name="session">The session, on PostgreSQL</param>
    /// <returns>The task</returns>
    public static async Task RunPostgreSqlAsync(QuerySession session)
    {
        FixtureCrudder crudder = new CrudderFactory(session).Create<FixtureCrudder>();
        await RunBulkLoadAsync(session, crudder, rows => crudder.BulkCopyAsync(rows));
        await RunBulkLoadAsync(session, crudder, rows => crudder.BulkInsertUnnestAsync(rows));

        //senza nessun valore l'istruzione è valida, e si ferma solo sul nome obbligatorio
        Assert.Equal("23502", (await Assert.ThrowsAnyAsync<DbException>(() => crudder.BulkInsertUnnestAsync([new FixtureEntity { Notes = null }]))).SqlState);

        //con due colonne per riga supero i 65.535 parametri di un comando
        const int COUNT = 40000;
        Assert.Equal(COUNT, await crudder.BulkInsertUnnestAsync(Enumerable.Range(1, COUNT).Select(i => new FixtureEntity { Name = $"n{i}", CreatedAt = _createdAt.AddSeconds(i) })));
        Assert.Equal(_createdAt.AddSeconds(777), (await crudder.SelectWhereAsync(crudder.Table.Name.EqualTo("n777")))[0].CreatedAt);
        Assert.Equal(COUNT, await crudder.DeleteAllAsync());
    }

    /// <summary>
    /// Inserts rows with a bulk write: different sets of columns, an auto-increment key at 0, the same transaction as the other writes, a rollback, and the refusals
    /// </summary>
    /// <param name="session">The session, on PostgreSQL</param>
    /// <param name="crudder">The crudder of the template table</param>
    /// <param name="loadAsync">The bulk write</param>
    /// <returns>The task</returns>
    private static async Task RunBulkLoadAsync(QuerySession session, FixtureCrudder crudder, Func<IEnumerable<FixtureEntity>, Task<int>> loadAsync)
    {
        Assert.Equal(0, await loadAsync([]));

        //due insiemi di colonne: con le note e senza, e la chiave a 0 lasciata al database
        List<FixtureEntity> rows = [new() { Name = "a", CreatedAt = _createdAt }, new() { Name = "b", Notes = "n", CreatedAt = _createdAt }, new() { Id = 0, Name = "c", CreatedAt = _createdAt }];
        Assert.Equal(3, await loadAsync(rows));
        Assert.Equal(3L, await crudder.CountAsync());
        Assert.Equal(1L, await crudder.CountWhereAsync(crudder.Table.Notes.EqualTo("n")));
        Assert.All(rows, row => Assert.False(row.IsColumnChanged(crudder.Table.Name)));

        //con un valore nullo scritto e dentro una transazione annullata
        await session.BeginTransactionAsync();
        FixtureEntity withNull = new() { Name = "d", Notes = null, CreatedAt = _createdAt };
        Assert.Equal(1, await loadAsync([withNull]));
        await session.RollbackTransactionAsync();
        Assert.Equal(3L, await crudder.CountAsync());

        //un nome duplicato fa fallire il caricamento, che non scrive nulla
        await Assert.ThrowsAnyAsync<Exception>(() => loadAsync([new FixtureEntity { Name = "e", CreatedAt = _createdAt }, new FixtureEntity { Name = "a", CreatedAt = _createdAt }]));
        Assert.Equal(3L, await crudder.CountAsync());

        //senza colonne impostate il caricamento è rifiutato
        await Assert.ThrowsAsync<InvalidOperationException>(() => loadAsync([new FixtureEntity()]));
        Assert.Equal(3, await crudder.DeleteAllAsync());
    }
}
