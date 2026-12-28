using System;
using System.Threading.Tasks;
using Xunit;
using Zenze.Orm;
using Zenze.Providers.MySql;
using Zenze.Queries.Clauses;
using Zenze.Queries.Predicates;
using Zenze.Queries.Sessions;
using Zenze.Queries.Statements;
using Zenze.TestFixtures;
using Zenze.Tests.Support;

namespace Zenze.Tests;

/// <summary>
/// Protects the select a crudder creates without running it and the batch that reads the rows of more crudders
/// </summary>
public sealed class CrudderBatchTests
{
    /// <summary>
    /// Creates the select that SelectWhereAsync runs, with the sorting before the primary key, the limit and the tag of the caller
    /// </summary>
    [Fact]
    public async Task CreatesTheSelectWithoutRunningIt()
    {
        RecordingDbSession session = new();
        QuerySession querySession = new(session, MySqlDialect.Instance);
        FixtureCrudder crudder = new CrudderFactory(querySession).Create<FixtureCrudder>();

        Assert.EndsWith("ORDER BY `template`.`id` DESC", crudder.CreateSelectQuery(orderBy: [(crudder.Table.Id, SortDirection.Descending)]).GetQuery(MySqlDialect.Instance).query);
        SelectQuery query = crudder.CreateSelectQuery(new PredicateCollection().AddComparison(crudder.Table.Name, "a"), limit: 3, orderBy: [(crudder.Table.Name, SortDirection.Descending)]);

        Assert.Empty(session.Sql);
        await crudder.SelectQueryAsync(query);

        string sql = Assert.Single(session.Sql);
        Assert.Contains("WHERE `template`.`name` = @p0 ORDER BY `template`.`name` DESC, `template`.`id`", sql);
        Assert.EndsWith("LIMIT 3", sql);
    }

    /// <summary>
    /// Runs the reads one after the other when the session cannot batch, and keeps the rows of each read apart
    /// </summary>
    [Fact]
    public async Task RunsTheReadsOneByOneWithoutBatchSupport()
    {
        RecordingDbSession session = new();
        QuerySession querySession = new(session, MySqlDialect.Instance);
        FixtureCrudder crudder = new CrudderFactory(querySession).Create<FixtureCrudder>();
        CrudderBatch batch = new CrudderFactory(querySession).CreateBatch();

        BatchRows<FixtureEntity> first = batch.Add(crudder, crudder.CreateSelectQuery(limit: 1));
        BatchRows<FixtureEntity> second = batch.Add(crudder, crudder.CreateSelectQuery(new PredicateCollection().AddComparison(crudder.Table.Name, "x")));
        Assert.Throws<InvalidOperationException>(() => first.Rows);
        await batch.ExecuteAsync();

        Assert.Equal(2, session.Sql.Count);
        Assert.Empty(first.Rows);
        Assert.Empty(second.Rows);
        await Assert.ThrowsAsync<InvalidOperationException>(() => batch.ExecuteAsync());
        Assert.Throws<InvalidOperationException>(() => batch.Add(crudder, crudder.CreateSelectQuery()));
    }

    /// <summary>
    /// Accepts an empty batch and refuses a missing crudder or select
    /// </summary>
    [Fact]
    public async Task ChecksTheArguments()
    {
        QuerySession querySession = new(new RecordingDbSession(), MySqlDialect.Instance);
        FixtureCrudder crudder = new CrudderFactory(querySession).Create<FixtureCrudder>();
        CrudderBatch batch = new CrudderFactory(querySession).CreateBatch();

        FixtureCrudder? noCrudder = null;
        SelectQuery? noQuery = null;
#pragma warning disable CS8604
        Assert.Throws<ArgumentNullException>(() => batch.Add(noCrudder, crudder.CreateSelectQuery()));
        Assert.Throws<ArgumentNullException>(() => batch.Add(crudder, noQuery));
#pragma warning restore CS8604
        await batch.ExecuteAsync();
    }
}
