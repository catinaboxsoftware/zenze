using System;
using Xunit;
using Zenze.Queries.Expressions;
using Zenze.Queries.Predicates;
using Zenze.Queries.Statements;
using static Zenze.Queries.Expressions.SqlExpression;
using static Zenze.Tests.Support.Sql;

namespace Zenze.Tests;

/// <summary>
/// Protects parameter naming: sharing of equal values and conflicts between explicit parameters.
/// </summary>
public sealed class ParameterTests
{
    /// <summary>
    /// Checks that equal simple values of the same type share a parameter.
    /// </summary>
    [Fact]
    public void EqualSimpleValuesOfTheSameTypeShareAParameter()
    {
        var utc = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var local = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Local);
        var query = new SelectQuery().From("t");
        query.GetWhere()
            .AddComparison("a", 1).AddComparison("b", 1L).AddComparison("c", 1)
            .AddComparison("d", 1.0m).AddComparison("e", 1.00m)
            .AddComparison("f", utc).AddComparison("g", local).AddComparison("h", utc)
            .AddComparison("i", "x").AddComparison("j", "X").AddComparison("k", "x")
            .AddComparison("l", new byte[] { 1 }).AddComparison("m", new byte[] { 1 })
            .AddComparison("n", new[] { 5, 5, 6 }, Operator.In);
        Assert.Equal("SELECT * FROM `t` WHERE `a` = @p0 AND `b` = @p1 AND `c` = @p0 AND `d` = @p2 AND `e` = @p3 AND `f` = @p4 AND `g` = @p5 AND `h` = @p4 AND `i` = @p6 AND `j` = @p7 AND `k` = @p6 AND `l` = @p8 AND `m` = @p9 AND `n` IN (@p10, @p10, @p11)",
            GetMySql(query));
    }

    /// <summary>
    /// Checks that the same expression has the same text everywhere.
    /// </summary>
    [Fact]
    public void TheSameExpressionHasTheSameTextEverywhere()
    {
        var status = Case("o.status").When("paid", "Pagato").Else("Altro");
        var sql = GetMySql(new SelectQuery().Select(status.As("s")).From("orders", "o").GroupBy(status));
        Assert.Equal("SELECT CASE `o`.`status` WHEN @p0 THEN @p1 ELSE @p2 END AS `s` FROM `orders` AS `o` GROUP BY CASE `o`.`status` WHEN @p0 THEN @p1 ELSE @p2 END", sql);
    }

    /// <summary>
    /// Checks that explicit parameters conflicting values throw.
    /// </summary>
    [Fact]
    public void ExplicitParametersConflictingValuesThrow()
    {
        var query = new SelectQuery().From("t");
        query.GetWhere().AddRaw("a = @x");
        query.Parameters["@x"] = 1;
        Assert.Equal(1, GetMySqlParameters(query)["@x"]);

        var innerQuery = new SelectQuery().From("u");
        innerQuery.GetWhere().AddRaw("b = @x");
        innerQuery.Parameters["@x"] = 2;
        query.GetWhere().AddComparison("c", innerQuery, Operator.In);
        Assert.Throws<InvalidOperationException>(() => GetMySql(query));
    }
}
