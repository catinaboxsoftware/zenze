using System;
using System.Linq;
using Xunit;
using Zenze.Providers.MySql;
using Zenze.Providers.MySql.Indexes;
using Zenze.Queries.Clauses;
using Zenze.Queries.Expressions;
using Zenze.Queries.Modifiers;
using Zenze.Queries.Statements;
using static Zenze.Queries.Expressions.SqlExpression;
using static Zenze.Queries.Expressions.SqlWindow;
using static Zenze.Tests.Support.Sql;

namespace Zenze.Tests;

/// <summary>
/// Protects count query derivation, query cloning and optimizer hints.
/// </summary>
public sealed class CountCloneHintTests
{
    /// <summary>
    /// Checks that count is direct when only from join where matter.
    /// </summary>
    [Fact]
    public void CountIsDirectWhenOnlyFromJoinWhereMatter()
    {
        var query = new SelectQuery().AddTag("list")
            .Select("o.id").Select(Upper("u.name").As("n"), RowNumberOver(OrderBy("o.id")).As("rn"))
            .From("orders", "o")
            .InnerJoin(("users", "u"), "id", "o.user_id")
            .AddTableHint("o", IndexHint.Force("idx_status"))
            .OrderBy("o.created_at", SortDirection.Descending).Limit(20).Offset(40).ForUpdate();
        query.GetWhere().AddComparison("o.status", "paid");
        Assert.Equal("/* list */ SELECT COUNT(*) AS `total` FROM `orders` AS `o` FORCE INDEX (`idx_status`) INNER JOIN `users` AS `u` ON `u`.`id` = `o`.`user_id` WHERE `o`.`status` = @p0",
            GetMySql(query.CreateCountQuery("total")));
    }

    /// <summary>
    /// Checks that count uses a derived table when rows are combined.
    /// </summary>
    [Theory]
    [InlineData("distinct")]
    [InlineData("group")]
    [InlineData("aggregate")]
    [InlineData("nested aggregate")]
    [InlineData("raw")]
    [InlineData("union")]
    public void CountUsesADerivedTableWhenRowsAreCombined(string kind)
    {
        var query = new SelectQuery().From("t");
        switch (kind)
        {
            case "distinct":
                query.Select("a").Distinct();
                break;
            case "group":
                query.Select("a").GroupBy("a");
                break;
            case "aggregate":
                query.Select(Sum("a").As("s"));
                break;
            case "nested aggregate":
                query.Select(Divide(Sum("a"), Count()).As("m"));
                break;
            case "raw":
                query.SelectRaw("a");
                break;
            case "union":
                query.Select("a").Union(new SelectQuery().Select("a").From("u"));
                break;
        }
        Assert.StartsWith("SELECT COUNT(*) FROM (SELECT ", GetMySql(query.CreateCountQuery()));
        Assert.EndsWith(") AS `count_source`", GetMySql(query.CreateCountQuery()));
    }

    /// <summary>
    /// Checks that count keeps ctes outside and is independent.
    /// </summary>
    [Fact]
    public void CountKeepsCtesOutsideAndIsIndependent()
    {
        var recentQuery = new SelectQuery().Select("user_id").From("orders");
        var query = new SelectQuery().With("recent", recentQuery).From("recent", "r");
        query.GetWhere().AddComparison("r.user_id", 1);
        var countQuery = query.CreateCountQuery();
        query.GetWhere().AddComparison("r.extra", 2);
        Assert.Equal("WITH `recent` AS (SELECT `user_id` FROM `orders`) SELECT COUNT(*) FROM `recent` AS `r` WHERE `r`.`user_id` = @p0", GetMySql(countQuery));
    }

    /// <summary>
    /// Checks that clone is independent from the original.
    /// </summary>
    [Fact]
    public void CloneIsIndependentFromTheOriginal()
    {
        var originalQuery = new SelectQuery().Select("o.id").From("orders", "o").OrderBy("o.id");
        originalQuery.GetWhere().AddComparison("o.status", "paid");
        var cloneQuery = originalQuery.Clone().Limit(10).Select("o.total").InnerJoin(("users", "u"), "id", "o.user_id");
        cloneQuery.GetWhere().AddComparison("o.total", 100);

        Assert.Equal("SELECT `o`.`id` FROM `orders` AS `o` WHERE `o`.`status` = @p0 ORDER BY `o`.`id` ASC", GetMySql(originalQuery));
        Assert.Equal("SELECT `o`.`id`, `o`.`total` FROM `orders` AS `o` INNER JOIN `users` AS `u` ON `u`.`id` = `o`.`user_id` WHERE `o`.`status` = @p0 AND `o`.`total` = @p1 ORDER BY `o`.`id` ASC LIMIT 10", GetMySql(cloneQuery));
    }

    /// <summary>
    /// Checks that optimizer hints go right after select.
    /// </summary>
    [Fact]
    public void OptimizerHintsGoRightAfterSelect()
    {
        var query = new SelectQuery().Select("a").Distinct().From("t", "x")
            .AddHint(OptimizerHint.MaxExecutionTime(1000), OptimizerHint.JoinOrder("x", "y"), OptimizerHint.Index("x", "i1", "i2"),
                  OptimizerHint.NoMerge(), OptimizerHint.SetVar("sort_buffer_size", 16777216), OptimizerHint.SetVar("optimizer_switch", "index_merge=off"));
        Assert.Equal("SELECT /*+ MAX_EXECUTION_TIME(1000) JOIN_ORDER(`x`, `y`) INDEX(`x` `i1`, `i2`) NO_MERGE() SET_VAR(sort_buffer_size=16777216) SET_VAR(optimizer_switch='index_merge=off') */ DISTINCT `a` FROM `t` AS `x`",
            GetMySql(query));
        Assert.Throws<NotSupportedException>(() => GetAnsiSql(query));
    }

    /// <summary>
    /// Checks that statement level hints stay outside a derived count.
    /// </summary>
    [Fact]
    public void StatementLevelHintsStayOutsideADerivedCount()
    {
        var query = new SelectQuery().Select("a").Distinct().From("t")
            .AddHint(OptimizerHint.MaxExecutionTime(500), OptimizerHint.Index("t", "i"));
        Assert.Equal("SELECT /*+ MAX_EXECUTION_TIME(500) */ COUNT(*) FROM (SELECT /*+ INDEX(`t` `i`) */ DISTINCT `a` FROM `t`) AS `count_source`",
            GetMySql(query.CreateCountQuery()));
    }

    /// <summary>
    /// Checks that optimizer hints cannot close the comment.
    /// </summary>
    [Fact]
    public void OptimizerHintsCannotCloseTheComment()
    {
        Assert.Throws<ArgumentException>(() => OptimizerHint.Index("o */ DROP TABLE x; /*", "i"));
        Assert.Throws<ArgumentException>(() => OptimizerHint.SetVar("x */ y", 1));
        Assert.Throws<ArgumentException>(() => OptimizerHint.SetVar("v", "a*/b"));
        Assert.Throws<ArgumentException>(() => new OptimizerHint("BAD NAME"));
        Assert.Equal("INDEX(`o``x` `i`)", OptimizerHint.Index("o`x", "i").ToString());
    }

    /// <summary>
    /// Checks that a modifier added to a copy of a query does not change the original.
    /// </summary>
    [Fact]
    public void CloneDoesNotShareTheModifiers()
    {
        SelectQuery query = new SelectQuery().Select("a").From("t");
        query.Clone().AddModifier(IgnoreModifier.Instance);
        Assert.EndsWith("FROM `t`", query.GetQuery(MySqlDialect.Instance).query);
    }
}
