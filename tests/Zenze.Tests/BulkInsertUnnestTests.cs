using System;
using System.Threading.Tasks;
using Xunit;
using Zenze.Orm;
using Zenze.Orm.PostgreSql;
using Zenze.Providers.MySql;
using Zenze.Providers.PostgreSql;
using Zenze.Queries.Mapping;
using Zenze.Queries.Sessions;
using Zenze.TestFixtures;
using Zenze.Tests.Support;

namespace Zenze.Tests;

/// <summary>
/// Checks the statements of BulkInsertUnnestAsync without a database
/// </summary>
public sealed class BulkInsertUnnestTests
{
    /// <summary>
    /// Checks that the rows with the same columns go in one statement with one array for each column, NULL for a column without values, on the schema of the map
    /// </summary>
    [Fact]
    public async Task WritesOneArrayForEachColumn()
    {
        RecordingDbSession recording = new();
        QuerySession session = new(recording, PostgreSqlDialect.Instance);
        FixtureCrudder crudder = new CrudderFactory(session, new TableMapFactory(session, "tenant")).Create<FixtureCrudder>();
        crudder.TagQueries = false;
        await crudder.BulkInsertUnnestAsync([new FixtureEntity { Name = "a", Notes = null }, new FixtureEntity { Name = "b", Notes = null }]);
        Assert.Equal("INSERT INTO \"tenant\".\"template\" (\"name\", \"notes\") SELECT unnest(@p0), NULL", Assert.Single(recording.Sql));
    }

    /// <summary>
    /// Checks that when every value is null the rows are counted with a series, since there is no array to expand
    /// </summary>
    [Fact]
    public async Task CountsTheRowsWithoutValues()
    {
        RecordingDbSession recording = new();
        FixtureCrudder crudder = new CrudderFactory(new QuerySession(recording, PostgreSqlDialect.Instance)).Create<FixtureCrudder>();
        crudder.TagQueries = false;
        await crudder.BulkInsertUnnestAsync([new FixtureEntity { Notes = null }, new FixtureEntity { Notes = null }]);
        Assert.Equal("INSERT INTO \"template\" (\"notes\") SELECT NULL FROM (SELECT generate_series(1, 2)) AS \"source\"", Assert.Single(recording.Sql));
    }

    /// <summary>
    /// Checks that a session on another database is refused before running a statement
    /// </summary>
    [Fact]
    public async Task RefusesAnotherDatabase()
    {
        RecordingDbSession recording = new();
        FixtureCrudder crudder = new CrudderFactory(new QuerySession(recording, MySqlDialect.Instance)).Create<FixtureCrudder>();
        await Assert.ThrowsAsync<NotSupportedException>(() => crudder.BulkInsertUnnestAsync([new FixtureEntity { Name = "a" }]));
        Assert.Empty(recording.Sql);
    }
}
