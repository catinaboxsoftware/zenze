using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Threading.Tasks;
using Xunit;
using Zenze.Ado;
using Zenze.Orm;
using Zenze.Queries.Modifiers;
using Zenze.Queries.Predicates;
using Zenze.Queries.Sessions;
using Zenze.Queries.Statements;
using Zenze.TestFixtures;
using Zenze.Tests.Support;

namespace Zenze.Tests;

/// <summary>
/// Protects the points where a dialect can write a clause in another place or form than the standard one: the limit after the keyword, the locks on the tables, the tables of an UPDATE in a FROM clause,
/// the whole INSERT, NULL without a parameter, typed parameters and the limit of rows of an INSERT
/// </summary>
public sealed class DialectHookTests
{
    /// <summary>
    /// Checks that the limit goes after SELECT and DISTINCT only when it applies to the whole query: with rows to skip or combined queries it stays at the end, and a limit of zero never needs the offset
    /// </summary>
    [Fact]
    public void WritesTheLimitAfterTheKeyword()
    {
        Assert.Equal("SELECT TOP (5) [id] FROM [t] ORDER BY [id] ASC", GetSql(new SelectQuery().Select("id").From("t").OrderBy("id").Limit(5)));
        Assert.Equal("SELECT DISTINCT TOP (5) [id] FROM [t]", GetSql(new SelectQuery().Distinct().Select("id").From("t").Limit(5)));
        Assert.Equal("SELECT [id] FROM [t] ORDER BY [id] ASC OFFSET 10 ROWS FETCH NEXT 5 ROWS ONLY", GetSql(new SelectQuery().Select("id").From("t").OrderBy("id").Limit(5).Offset(10)));
        Assert.Equal("SELECT TOP (0) [id] FROM [t]", GetSql(new SelectQuery().Select("id").From("t").Limit(0).Offset(10)));
        Assert.Equal("SELECT [id] FROM [a] UNION (SELECT TOP (1) [id] FROM [b]) FETCH FIRST 5 ROWS ONLY", GetSql(new SelectQuery().Select("id").From("a").Union(new SelectQuery().Select("id").From("b").Limit(1)).Limit(5)));

        Assert.Equal("DELETE TOP (100) FROM [logs] WHERE [old] = @p0", GetSql(new DeleteQuery().From("logs").Where(w => w.AddComparison("old", true)).Limit(100)));
        Assert.Equal("UPDATE TOP (100) [logs] SET [old] = @p0 WHERE [old] = @p1", GetSql(new UpdateQuery().Update("logs").Set("old", true).Where(w => w.AddComparison("old", false)).Limit(100)));
        Assert.Throws<NotSupportedException>(() => GetSql(new DeleteQuery().From("logs").WithoutWhere().OrderBy("id").Limit(100)));
    }

    /// <summary>
    /// Checks that the row lock is written on every table the query reads, joined ones included, but not on a subquery in FROM nor on the tables of the subqueries of its conditions, which have their own locks
    /// </summary>
    [Fact]
    public void WritesTheLockOnTheTablesOfTheQuery()
    {
        Assert.Equal("SELECT [o].[id] FROM [orders] AS [o] WITH (UPDLOCK, READPAST) INNER JOIN [users] AS [u] WITH (UPDLOCK, READPAST) ON [u].[id] = [o].[user_id]",
            GetSql(new SelectQuery().Select("o.id").From("orders", "o").InnerJoin(("users", "u"), "id", "o.user_id").ForUpdate(LockWait.SkipLocked)));

        SelectQuery paidQuery = new SelectQuery().Select("order_id").From("payments");
        Assert.Equal("SELECT [id] FROM [orders] WITH (REPEATABLEREAD) WHERE [id] IN (SELECT [order_id] FROM [payments])", GetSql(new SelectQuery().Select("id").From("orders").Where(w => w.AddComparison("id", paidQuery, Operator.In)).ForShare()));
        Assert.Equal("SELECT * FROM [orders] WITH (UPDLOCK) INNER JOIN [users] WITH (UPDLOCK) ON [users].[id] IN (SELECT [order_id] FROM [payments])",
            GetSql(new SelectQuery().From("orders").InnerJoin(("users", null), new PredicateCollection().AddComparison("users.id", paidQuery, Operator.In)).ForUpdate()));
        Assert.Equal("SELECT * FROM (SELECT [id] FROM [orders] WITH (REPEATABLEREAD)) AS [a] CROSS JOIN [users] WITH (UPDLOCK)", GetSql(new SelectQuery().From(new SelectQuery().Select("id").From("orders").ForShare(), "a").CrossJoin(("users", null)).ForUpdate()));
    }

    /// <summary>
    /// Checks that an UPDATE and a DELETE on a table with an alias or joins name the table by its alias and write the tables in FROM, while a table alone keeps the short form
    /// </summary>
    [Fact]
    public void WritesTheTablesOfAnUpdateInFrom()
    {
        Assert.Equal("UPDATE [orders] SET [status] = @p0 WHERE [id] = @p1", GetSql(new UpdateQuery().Update("orders").Set("status", "paid").Where(w => w.AddComparison("id", 1))));
        Assert.Equal("UPDATE [o] SET [status] = @p0 FROM [orders] AS [o] WHERE [o].[id] = @p1", GetSql(new UpdateQuery().Update("orders", "o").Set("status", "paid").Where(w => w.AddComparison("o.id", 1))));
        Assert.Equal("UPDATE [o] SET [o].[country] = @p0 FROM [orders] AS [o] INNER JOIN [users] AS [u] ON [u].[id] = [o].[user_id] WHERE [u].[id] = @p1",
            GetSql(new UpdateQuery().Update("orders", "o").InnerJoin(("users", "u"), "id", "o.user_id").Set("o.country", "IT").Where(w => w.AddComparison("u.id", 1))));
        FixtureTableMap t = new("t", "shop");
        Assert.Equal("UPDATE [t] SET [notes] = @p0 FROM [shop].[template] AS [t] WHERE [t].[id] = @p1", GetSql(new UpdateQuery().Update(t).Set(t.Notes, "x").Where(t.Id.EqualTo(1))));

        Assert.Equal("DELETE FROM [orders] WHERE [id] = @p0", GetSql(new DeleteQuery().From("orders").Where(w => w.AddComparison("id", 1))));
        Assert.Equal("DELETE [o] FROM [orders] AS [o] WHERE [o].[id] = @p0", GetSql(new DeleteQuery().From("orders", "o").Where(w => w.AddComparison("o.id", 1))));
    }

    /// <summary>
    /// Checks that a dialect can write the whole INSERT, after the tags, or leave the ones it does not change to the standard form
    /// </summary>
    [Fact]
    public void LetsTheDialectWriteTheInsert()
    {
        InsertQuery Create() => new InsertQuery().AddTag("Users.Create").Into("users").Values(("email", "a"), ("age", 1)).NextRow().Values(("age", 2), ("email", "b"));
        Assert.Equal("/* Users.Create */ INSERT INTO [users] ([email], [age]) OUTPUT inserted.[id] VALUES (@p0, @p1), (@p2, @p3)", GetSql(Create().Returning("id")));
        Assert.Equal("/* Users.Create */ INSERT INTO [users] ([email], [age]) VALUES (@p0, @p1), (@p2, @p3)", GetSql(Create()));
        Assert.Throws<NotSupportedException>(() => GetSql(Create().Returning("id").Ignore()));
    }

    /// <summary>
    /// Checks that a NULL is written without a parameter where the dialect asks for it, and the typed parameters of equal values are shared only when their type is the same
    /// </summary>
    [Fact]
    public void WritesNullsAndTypedParameters()
    {
        (string sql, Dictionary<string, object?> parameters) = new InsertQuery().Into("t").Values(("a", null), ("b", "x"), ("c", "x"), ("d", new DbParameterValue("x", DbType.AnsiString)), ("e", DBNull.Value)).GetQuery(BracketSqlDialect.Instance);
        Assert.Equal("INSERT INTO [t] ([a], [b], [c], [d], [e]) VALUES (NULL, @p0, @p0, @p1, NULL)", sql);
        Assert.Equal(new object?[] { new DbParameterValue("x", DbType.String) { Size = 4000 }, new DbParameterValue("x", DbType.AnsiString) }, parameters.Values);

        //due decimali uguali con scala diversa restano due parametri anche con il tipo, come senza
        Assert.Equal(2, new InsertQuery().Into("t").Values(("a", new DbParameterValue(1.0m, DbType.Decimal)), ("b", new DbParameterValue(1.00m, DbType.Decimal))).GetQuery(AnsiSqlDialect.Instance).parameters.Count);
        Assert.Equal("INSERT INTO \"t\" (\"a\") VALUES (@p0)", new InsertQuery().Into("t").Values(("a", null)).GetQuery(AnsiSqlDialect.Instance).query);
    }

    /// <summary>
    /// Checks that a bulk insert is split by the rows an INSERT accepts too, not only by its parameters
    /// </summary>
    [Fact]
    public async Task SplitsTheBulkInsertByRows()
    {
        RecordingDbSession recorder = new();
        await using QuerySession session = new(recorder, BracketSqlDialect.Instance);
        FixtureCrudder crudder = new CrudderFactory(session).Create<FixtureCrudder>();
        await crudder.BulkInsertAsync(Enumerable.Range(1, 5).Select(i => new FixtureEntity { Name = $"n{i}", CreatedAt = new DateTime(2026, 1, i) }));
        Assert.Equal(3, recorder.Sql.Count);
        Assert.EndsWith("VALUES (@p0, @p1), (@p2, @p3)", recorder.Sql[0]);
        Assert.EndsWith("VALUES (@p0, @p1)", recorder.Sql[2]);
    }

    /// <summary>
    /// Checks that the indented form leaves the keywords inside square brackets and the hints of a table on their line
    /// </summary>
    [Fact]
    public void IndentsBracketsAndTableHints()
    {
        Assert.Equal("SELECT [a FROM ]] b]\nFROM [t] WITH (UPDLOCK)\nWHERE [id] = @p0", new SelectQuery().Select("a FROM ] b").From("t").Where(w => w.AddComparison("id", 1)).ForUpdate().GetQuery(BracketSqlDialect.Instance, QueryFormat.Indented).query);
    }

    /// <summary>
    /// Gets the SQL text of a query in the dialect that uses every hook
    /// </summary>
    /// <param name="query">The query</param>
    /// <returns>The SQL text</returns>
    private static string GetSql(IQuery query) => query.GetQuery(BracketSqlDialect.Instance).query;
}
