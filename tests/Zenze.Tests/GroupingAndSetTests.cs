using System;
using Xunit;
using Zenze.Queries.Expressions;
using Zenze.Queries.Predicates;
using Zenze.Queries.Statements;
using static Zenze.Queries.Expressions.SqlExpression;
using static Zenze.Tests.Support.Sql;

namespace Zenze.Tests;

/// <summary>
/// Protects the SQL written for GROUP BY, HAVING, ROLLUP, CUBE, GROUPING SETS and set operations.
/// </summary>
public sealed class GroupingAndSetTests
{
    /// <summary>
    /// Creates a query selecting two columns and a sum, to be grouped by the test
    /// </summary>
    private static SelectQuery CreateGroupedQuery() => new SelectQuery().Select("a", "b").Select(Sum("v").As("s")).From("t");

    /// <summary>
    /// Checks that group by and having.
    /// </summary>
    [Fact]
    public void GroupByAndHaving()
    {
        var query = CreateGroupedQuery().GroupBy("a", "b");
        query.GetHaving().AddComparison(Sum("v"), 10, Operator.GreaterThan);
        Assert.Equal("SELECT `a`, `b`, SUM(`v`) AS `s` FROM `t` GROUP BY `a`, `b` HAVING SUM(`v`) > @p0", GetMySql(query));
    }

    /// <summary>
    /// Checks that rollup depends on the dialect.
    /// </summary>
    [Fact]
    public void RollupDependsOnTheDialect()
    {
        var query = CreateGroupedQuery().GroupBy("a", "b").WithRollup();
        Assert.EndsWith("GROUP BY `a`, `b` WITH ROLLUP", GetMySql(query));
        Assert.EndsWith("GROUP BY ROLLUP (\"a\", \"b\")", GetAnsiSql(query));
        Assert.Equal("GROUPING(`a`, `b`)", GetMySql(new SelectQuery().Select(Grouping("a", "b")).From("t"))["SELECT ".Length..^" FROM `t`".Length]);
        Assert.Throws<InvalidOperationException>(() => GetMySql(new SelectQuery().From("t").WithRollup()));
    }

    /// <summary>
    /// Checks that cube and grouping sets are ansi only.
    /// </summary>
    [Fact]
    public void CubeAndGroupingSetsAreAnsiOnly()
    {
        var cubeQuery = CreateGroupedQuery().GroupBy("a", "b").WithCube();
        Assert.EndsWith("GROUP BY CUBE (\"a\", \"b\")", GetAnsiSql(cubeQuery));
        Assert.Throws<NotSupportedException>(() => GetMySql(cubeQuery));

        var setsQuery = CreateGroupedQuery().GroupingSets(["a", "b"], ["a"], []);
        Assert.EndsWith("GROUP BY GROUPING SETS ((\"a\", \"b\"), (\"a\"), ())", GetAnsiSql(setsQuery));
        Assert.Throws<NotSupportedException>(() => GetMySql(setsQuery));
        Assert.Throws<InvalidOperationException>(() => GetAnsiSql(CreateGroupedQuery().GroupingSets(["a"]).GroupBy("b")));
    }

    /// <summary>
    /// Checks that set operations.
    /// </summary>
    [Fact]
    public void SetOperations()
    {
        SelectQuery CreateQuery(string table) => new SelectQuery().Select("id").From(table);
        var query = CreateQuery("a").Union(CreateQuery("b")).UnionAll(CreateQuery("c")).Intersect(CreateQuery("d")).IntersectAll(CreateQuery("e")).Except(CreateQuery("f")).ExceptAll(CreateQuery("g")).OrderBy("id").Limit(5);
        Assert.Equal("SELECT `id` FROM `a` UNION (SELECT `id` FROM `b`) UNION ALL (SELECT `id` FROM `c`) INTERSECT (SELECT `id` FROM `d`) INTERSECT ALL (SELECT `id` FROM `e`) EXCEPT (SELECT `id` FROM `f`) EXCEPT ALL (SELECT `id` FROM `g`) ORDER BY `id` ASC LIMIT 5",
            GetMySql(query));
    }
}
