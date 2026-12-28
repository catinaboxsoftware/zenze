using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Xunit;
using Zenze.Orm;
using Zenze.Orm.PostgreSql;
using Zenze.Orm.Sqlite;
using Zenze.Queries.Sessions;
using Zenze.TestFixtures;

namespace Zenze.IntegrationTests;

/// <summary>
/// Runs the crudder extensions of Zenze.Orm.Sqlite on the template table whose name is unique, empty at the start
/// </summary>
public static class SqliteOrmExtensionsScenario
{
    /// <summary>
    /// Holds the creation date of the rows of the scenario
    /// </summary>
    private static readonly DateTime _createdAt = new(2026, 1, 1);

    /// <summary>
    /// Updates with the Ignore extensions of SQLite, and checks that the bulk writes of PostgreSQL refuse the session
    /// </summary>
    /// <param name="session">The session, on SQLite</param>
    /// <returns>The task</returns>
    public static async Task RunAsync(QuerySession session)
    {
        FixtureCrudder crudder = new CrudderFactory(session).Create<FixtureCrudder>();
        List<FixtureEntity> rows = [new() { Name = "a", CreatedAt = _createdAt }, new() { Name = "b", CreatedAt = _createdAt }];
        Assert.Equal(2, await crudder.InsertManyAsync(rows));
        rows[1].Name = "a";
        Assert.Equal(0, await crudder.UpdateIgnoreAsync(rows[1]));
        rows[1].Name = "a";
        Assert.Equal(0, await crudder.UpdateManyIgnoreAsync([rows[1]]));
        rows[1].Name = "c";
        Assert.Equal(1, await crudder.UpdateIgnoreAsync(rows[1]));
        await Assert.ThrowsAsync<InvalidOperationException>(() => crudder.BulkCopyAsync([new FixtureEntity { Name = "x", CreatedAt = _createdAt }]));
        await Assert.ThrowsAsync<NotSupportedException>(() => crudder.BulkInsertUnnestAsync([new FixtureEntity { Name = "x", CreatedAt = _createdAt }]));
    }
}
