using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MySqlConnector;
using Xunit;
using Zenze.Providers.MySql;
using Zenze.Providers.MySql.Indexes;
using Zenze.Queries.Clauses;
using Zenze.Queries.Expressions;
using Zenze.Queries.Modifiers;
using Zenze.Queries.Predicates;
using Zenze.Queries.Sessions;
using Zenze.Queries.Statements;
using static Zenze.Queries.Expressions.SqlExpression;
using static Zenze.Queries.Expressions.SqlWindow;

namespace Zenze.IntegrationTests;

/// <summary>
/// Runs the generated SQL on a real MySQL server, to check that MySQL accepts it and returns the expected rows.
/// </summary>
/// <param name="db">The MySQL server shared by the collection</param>
[Collection("mysql")]
public sealed class SelectQueryMySqlTests(MySqlFixture db)
{
    /// <summary>
    /// Reads a column of the rows as integers.
    /// </summary>
    private static int[] GetInts(List<object?[]> rows, int column = 0) => [.. rows.Select(row => Convert.ToInt32(row[column]))];

    /// <summary>
    /// Checks that LIKE with ESCAPE matches a wildcard of the searched text as text, also with the backslash, which MySQL writes doubled in the literal.
    /// </summary>
    [Fact]
    public async Task LikeEscapesTheWildcards()
    {
        await db.ExecuteAsync("DROP TABLE IF EXISTS like_items; CREATE TABLE like_items (name VARCHAR(20) NOT NULL); INSERT INTO like_items VALUES ('50% off'), ('500 off'), ('a_b'), ('axb')");
        SelectQuery percentQuery = new SelectQuery().Select("name").From("like_items").Where(new PredicateCollection().AddLike("name", $"%{LikePattern.Escape("50%", '\\')}%", '\\'));
        Assert.Equal(new object?[] { "50% off" }, (await db.GetRowsAsync(percentQuery)).Select(row => row[0]));
        SelectQuery underscoreQuery = new SelectQuery().Select("name").From("like_items").Where(new PredicateCollection().AddLike("name", LikePattern.Escape("a_b", '!'), '!'));
        Assert.Equal(new object?[] { "a_b" }, (await db.GetRowsAsync(underscoreQuery)).Select(row => row[0]));
    }

    /// <summary>
    /// Checks that join where order and paging.
    /// </summary>
    [Fact]
    public async Task JoinWhereOrderAndPaging()
    {
        var query = new SelectQuery().Select("o.id")
            .From("orders", "o").InnerJoin(("users", "u"), "id", "o.user_id")
            .OrderBy("o.id").Limit(2).Offset(1);
        query.GetWhere().AddComparison("u.country", "IT").AddComparison("o.status", new[] { "paid", "sent" }, Operator.In);
        Assert.Equal(new[] { 2, 3 }, GetInts(await db.GetRowsAsync(query)));
    }

    /// <summary>
    /// Checks that count queries match the unpaged rows.
    /// </summary>
    [Fact]
    public async Task CountQueriesMatchTheUnpagedRows()
    {
        var directQuery = new SelectQuery().Select("o.id").From("orders", "o").InnerJoin(("users", "u"), "id", "o.user_id").OrderBy("o.id").Limit(1);
        directQuery.GetWhere().AddComparison("u.country", "IT");
        Assert.Equal(3, await db.GetCountAsync(directQuery.CreateCountQuery()));

        var groupedQuery = new SelectQuery().Select("user_id").Select(Sum("total").As("tot")).From("orders").GroupBy("user_id").Limit(1);
        groupedQuery.GetHaving().AddComparison(Sum("total"), 20, Operator.GreaterThan);
        Assert.Equal(3, await db.GetCountAsync(groupedQuery.CreateCountQuery()));
    }

    /// <summary>
    /// Checks that same case in select and group by works with only full group by.
    /// </summary>
    [Fact]
    public async Task SameCaseInSelectAndGroupByWorksWithOnlyFullGroupBy()
    {
        //eseguo senza prepared statement, il default di MySqlConnector, dove i parametri condivisi rendono identico il testo in SELECT e GROUP BY
        var status = Case("status").When("paid", "Pagato").When("sent", "Spedito").Else("Altro");
        var query = new SelectQuery().Select(status.As("s")).Select(Count().As("n")).From("orders").GroupBy(status).OrderBy(status);
        var rows = await db.GetRowsAsync(query);
        Assert.Equal(new string?[] { "Altro", "Pagato", "Spedito" }, rows.Select(row => row[0] as string).ToArray());
        Assert.Equal(new[] { 1, 3, 1 }, GetInts(rows, 1));
    }

    /// <summary>
    /// Checks that with prepared statements group by the alias.
    /// </summary>
    [Fact]
    public async Task WithPreparedStatementsGroupByTheAlias()
    {
        //verifico che con i prepared statement lato server, dove ogni parametro diventa un "?", il CASE ripetuto è rifiutato e l'alias funziona
        var status = Case("status").When("paid", "Pagato").When("sent", "Spedito").Else("Altro");
        var byExpressionQuery = new SelectQuery().Select(status.As("s")).Select(Count().As("n")).From("orders").GroupBy(status);
        var error = await Assert.ThrowsAsync<MySqlException>(() => db.GetRowsAsync(byExpressionQuery, prepare: true));
        Assert.Equal(1055, error.Number);

        var byAliasQuery = new SelectQuery().Select(status.As("s")).Select(Count().As("n")).From("orders").GroupBy("s").OrderBy("s");
        var rows = await db.GetRowsAsync(byAliasQuery, prepare: true);
        Assert.Equal(new string?[] { "Altro", "Pagato", "Spedito" }, rows.Select(row => row[0] as string).ToArray());
    }

    /// <summary>
    /// Checks that rollup with grouping and order by.
    /// </summary>
    [Fact]
    public async Task RollupWithGroupingAndOrderBy()
    {
        var query = new SelectQuery()
            .Select(Case().When(w => w.AddComparison(SqlExpression.Grouping("u.country"), 1), "Totale").Else(Column("u.country")).As("paese"), Sum("o.total").As("tot"))
            .From("orders", "o").InnerJoin(("users", "u"), "id", "o.user_id")
            .GroupBy("u.country").WithRollup()
            .OrderBy(SqlExpression.Grouping("u.country")).OrderBy("u.country");
        var rows = await db.GetRowsAsync(query);
        Assert.Equal(new string?[] { "FR", "IT", "Totale" }, rows.Select(row => row[0] as string).ToArray());
        Assert.Equal(new[] { 65m, 325m, 390m }, rows.Select(row => Convert.ToDecimal(row[1])).ToArray());
    }

    /// <summary>
    /// Checks that latest order per user with row number in a cte.
    /// </summary>
    [Fact]
    public async Task LatestOrderPerUserWithRowNumberInACte()
    {
        var rankedQuery = new SelectQuery().Select("o.user_id", "o.id")
            .Select(RowNumberOver(PartitionBy("o.user_id").OrderBy("o.created_at", SortDirection.Descending)).As("rn"))
            .From("orders", "o");
        var latestQuery = new SelectQuery().With("ranked", rankedQuery).Select("r.id").From("ranked", "r").OrderBy("r.user_id");
        latestQuery.GetWhere().AddComparison("r.rn", 1);
        Assert.Equal(new[] { 2, 3, 5 }, GetInts(await db.GetRowsAsync(latestQuery)));
    }

    /// <summary>
    /// Checks that window aggregates and frames.
    /// </summary>
    [Fact]
    public async Task WindowAggregatesAndFrames()
    {
        var query = new SelectQuery().Select("id")
            .Select(Sum("total").Over(OrderBy("id")).As("running"), LagOver("total", OrderBy("id"), 1, 0).As("prev"), Count().Over().As("n"))
            .From("orders").OrderBy("id");
        var rows = await db.GetRowsAsync(query);
        Assert.Equal(new[] { 20m, 25m, 325m, 375m, 390m }, rows.Select(row => Convert.ToDecimal(row[1])).ToArray());
        Assert.Equal(0m, Convert.ToDecimal(rows[0][2]));
        Assert.All(rows, row => Assert.Equal(5L, Convert.ToInt64(row[3])));
    }

    /// <summary>
    /// Checks that intersect and except.
    /// </summary>
    [Fact]
    public async Task IntersectAndExcept()
    {
        SelectQuery CreateBuyersQuery(string status)
        {
            var query = new SelectQuery().Select("user_id").From("orders");
            query.GetWhere().AddComparison("status", status);
            return query;
        }
        var query = CreateBuyersQuery("paid").Intersect(CreateBuyersQuery("refunded").Union(CreateBuyersQuery("sent"))).OrderBy("user_id");
        Assert.Equal(new[] { 1, 3 }, GetInts(await db.GetRowsAsync(query)));

        var notBannedQuery = new SelectQuery().Select("id").From("users")
            .Except(new SelectQuery().Select("user_id").From("banned")).OrderBy("id");
        Assert.Equal(new[] { 1, 2 }, GetInts(await db.GetRowsAsync(notBannedQuery)));
    }

    /// <summary>
    /// Checks that cross join with a calendar.
    /// </summary>
    [Fact]
    public async Task CrossJoinWithACalendar()
    {
        var query = new SelectQuery().SelectCount().From("calendar", "d").CrossJoin(("users", "u"));
        Assert.Equal(9, await db.GetCountAsync(query));
    }

    /// <summary>
    /// Checks that index and optimizer hints are accepted.
    /// </summary>
    [Fact]
    public async Task IndexAndOptimizerHintsAreAccepted()
    {
        var query = new SelectQuery().Select("o.id")
            .From("orders", "o")
            .InnerJoin(("users", "u"), "id", "o.user_id")
            .AddTableHint("o", IndexHint.Use("idx_user").ForJoin().Ignore("idx_status").ForOrderBy())
            .AddTableHint("u", IndexHint.Force("PRIMARY"))
            .AddHint(OptimizerHint.MaxExecutionTime(5000), OptimizerHint.JoinOrder("u", "o"), OptimizerHint.NoIndex("u", "idx_email"),
                  OptimizerHint.SetVar("sort_buffer_size", 262144))
            .OrderBy("o.id");
        query.GetWhere().AddComparison("u.country", "IT");
        Assert.Equal(new[] { 1, 2, 3 }, GetInts(await db.GetRowsAsync(query)));
    }

    /// <summary>
    /// Checks that functions run on mysql.
    /// </summary>
    [Fact]
    public async Task FunctionsRunOnMysql()
    {
        var query = new SelectQuery()
            .Select(Concat(Column("email"), Value("/"), Column("country")).As("c"), Substring("email", 1, 4).As("s"), Length("email").As("l"), Coalesce("nickname", "?").As("n"), SqlExpression.JsonExtract("data", "$.city").As("city"), Cast("id", "CHAR(5)").As("cast"), Mod("id", 2).As("m"))
            .From("users").OrderBy("id").Limit(2);
        var rows = await db.GetRowsAsync(query);
        Assert.Equal("anna@x.it/IT", rows[0][0]);
        Assert.Equal("anna", rows[0][1]);
        Assert.Equal(9L, Convert.ToInt64(rows[0][2]));
        Assert.Equal("?", rows[1][3]);
        Assert.Equal("\"Milano\"", rows[1][4]?.ToString());
        Assert.Equal("1", rows[0][5]);
        Assert.Equal(0L, Convert.ToInt64(rows[1][6]));
    }

    /// <summary>
    /// Checks that group concat and conditional aggregates.
    /// </summary>
    [Fact]
    public async Task GroupConcatAndConditionalAggregates()
    {
        var query = new SelectQuery().Select("user_id")
            .Select(SqlExpression.GroupConcat("status", distinct: true).OrderBy("status").Separator(" | ").As("statuses"), Sum(Case().When(w => w.AddComparison("status", "paid"), Multiply("price", "qty")).Else(0)).As("paid"))
            .From("orders").GroupBy("user_id").OrderBy("user_id");
        var rows = await db.GetRowsAsync(query);
        Assert.Equal("paid | sent", rows[0][1]);
        Assert.Equal(20m, Convert.ToDecimal(rows[0][2]));
        Assert.Equal("paid | refunded", rows[2][1]);
    }

    /// <summary>
    /// Checks that empty in list returns no rows.
    /// </summary>
    [Fact]
    public async Task EmptyInListReturnsNoRows()
    {
        var query = new SelectQuery().From("users");
        query.GetWhere().AddComparison("id", Array.Empty<int>(), Operator.In);
        Assert.Empty(await db.GetRowsAsync(query));
    }

    /// <summary>
    /// Checks that recursive cte.
    /// </summary>
    [Fact]
    public async Task RecursiveCte()
    {
        var anchorQuery = new SelectQuery().Select(SqlExpression.Value(1).As("n"));
        var stepQuery = new SelectQuery().Select(Add("n", 1)).From("seq");
        stepQuery.GetWhere().AddComparison("n", 5, Operator.LessThan);
        var query = new SelectQuery().WithRecursive("seq", anchorQuery.UnionAll(stepQuery), "n").Select("n").From("seq");
        Assert.Equal(new[] { 1, 2, 3, 4, 5 }, GetInts(await db.GetRowsAsync(query)));
    }

    /// <summary>
    /// Checks that for update skip locked in a transaction.
    /// </summary>
    [Fact]
    public async Task ForUpdateSkipLockedInATransaction()
    {
        await using var connection = new MySqlConnection(db.ConnectionString);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        var query = new SelectQuery().Select("id").From("orders").OrderBy("id").Limit(1).ForUpdate(LockWait.SkipLocked);
        Assert.Equal(new[] { 1 }, GetInts(await db.GetRowsAsync(query, connection: connection, transaction: transaction)));
        await transaction.RollbackAsync();
    }

    /// <summary>
    /// Checks that limit inside an in subquery is rejected by mysql.
    /// </summary>
    [Fact]
    public async Task LimitInsideAnInSubqueryIsRejectedByMysql()
    {
        //verifico il limite noto di MySQL: LIMIT non è ammesso in una subquery IN, ALL, ANY o SOME (errore 1235)
        var topQuery = new SelectQuery().Select("user_id").From("orders").OrderBy("total", SortDirection.Descending).Limit(1);
        var query = new SelectQuery().From("users");
        query.GetWhere().AddComparison("id", topQuery, Operator.In);
        var error = await Assert.ThrowsAsync<MySqlException>(() => db.GetRowsAsync(query));
        Assert.Equal(1235, error.Number);
    }

    /// <summary>
    /// Checks that hostile texts used as values, names, aliases and tags are stored and read back as they are, and the table is not dropped.
    /// </summary>
    [Fact]
    public async Task HostileTextIsDataAndNotSql()
    {
        await using MySqlDataSource dataSource = new(db.ConnectionString);
        await using QuerySession session = new(dataSource, MySqlDialect.Instance);
        await InjectionScenario.RunAsync(session);
    }

    /// <summary>
    /// Checks that a select query given through Subquery runs as a value on a real server: as the argument of a function, with the parameters numbered with the ones around it.
    /// </summary>
    [Fact]
    public async Task SubqueryRunsAsAValue()
    {
        await db.ExecuteAsync("DROP TABLE IF EXISTS subquery_items; CREATE TABLE subquery_items (id INT PRIMARY KEY, name VARCHAR(10) NOT NULL); INSERT INTO subquery_items VALUES (1, 'a'), (2, 'b'), (3, 'c')");
        SelectQuery maxQuery = new SelectQuery().Select(Max("id")).From("subquery_items").Where(new PredicateCollection().AddComparison("name", new[] { "a", "b" }, Operator.In));
        SelectQuery query = new SelectQuery().Select(SqlExpression.Func("COALESCE", SqlExpression.Subquery(maxQuery), SqlExpression.Value(0)).As("top"), SqlExpression.Add(SqlExpression.Subquery(maxQuery), 10).As("shifted"));
        Assert.Equal(new object?[] { 2L, 12L }, (await db.GetRowsAsync(query)).Single());
    }
}
