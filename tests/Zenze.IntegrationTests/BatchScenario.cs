using System;
using System.Linq;
using System.Threading.Tasks;
using Xunit;
using Zenze.Orm;
using Zenze.Queries.Clauses;
using Zenze.Queries.Predicates;
using Zenze.Queries.Sessions;
using Zenze.TestFixtures;

namespace Zenze.IntegrationTests;

/// <summary>
/// Reads the rows of more selects with a <see cref="CrudderBatch"/> on a template table, the same on every database: in one round trip where the driver batches, one after the other otherwise
/// </summary>
public static class BatchScenario
{
    /// <summary>
    /// Inserts rows, reads them with two and with one select in a batch, and checks the rows of each
    /// </summary>
    /// <param name="session">The session, on a database with an empty template table</param>
    /// <returns>The task</returns>
    public static async Task RunAsync(QuerySession session)
    {
        FixtureCrudder crudder = new CrudderFactory(session).Create<FixtureCrudder>();
        DateTime createdAt = new(2026, 1, 1);
        await crudder.BulkInsertAsync([new FixtureEntity { Name = "a", CreatedAt = createdAt }, new FixtureEntity { Name = "b", CreatedAt = createdAt }, new FixtureEntity { Name = "c", CreatedAt = createdAt }]);

        //leggo con due select, la seconda ordinata e limitata, e verifico che ognuna riceva le proprie righe
        CrudderBatch batch = new CrudderFactory(session).CreateBatch();
        BatchRows<FixtureEntity> named = batch.Add(crudder, crudder.CreateSelectQuery(new PredicateCollection().AddComparison(crudder.Table.Name, "b")));
        BatchRows<FixtureEntity> last = batch.Add(crudder, crudder.CreateSelectQuery(limit: 2, orderBy: [(crudder.Table.Name, SortDirection.Descending)]));
        BatchRows<FixtureEntity> none = batch.Add(crudder, crudder.CreateSelectQuery(new PredicateCollection().AddComparison(crudder.Table.Name, "zzz")));
        await batch.ExecuteAsync();
        Assert.Equal("b", Assert.Single(named.Rows).Name);
        Assert.Equal(new[] { "c", "b" }, last.Rows.Select(row => row.Name));
        Assert.Empty(none.Rows);

        //con una sola select la lettura è la stessa di SelectWhereAsync
        CrudderBatch single = new CrudderFactory(session).CreateBatch();
        BatchRows<FixtureEntity> all = single.Add(crudder, crudder.CreateSelectQuery());
        await single.ExecuteAsync();
        Assert.Equal(new[] { "a", "b", "c" }, all.Rows.Select(row => row.Name));
    }
}
