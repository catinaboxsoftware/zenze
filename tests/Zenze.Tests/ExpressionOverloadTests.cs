using Xunit;
using Zenze.Queries.Clauses;
using Zenze.Queries.Expressions;
using Zenze.Queries.Statements;
using static Zenze.Queries.Expressions.SqlExpression;
using static Zenze.Queries.Expressions.SqlWindow;
using static Zenze.Tests.Support.Sql;

namespace Zenze.Tests;

/// <summary>
/// Protects the overloads of the expression builders: the functions, the arithmetic, the window functions and the CASE accept a column name or an expression,
/// and write the same SQL for both.
/// </summary>
public sealed class ExpressionOverloadTests
{
    /// <summary>
    /// Gets the MySQL text of an expression used as a selected column
    /// </summary>
    private static string GetMySqlSelect(ISqlExpression expression) => GetMySql(new SelectQuery().Select(expression).From("t"))["SELECT ".Length..^" FROM `t`".Length];

    /// <summary>
    /// Checks that the functions written on an expression, and those on a column name, write the same call.
    /// </summary>
    [Fact]
    public void FunctionsAcceptExpressionsAndColumnNames()
    {
        Assert.Equal("MIN(LOWER(`a`))", GetMySqlSelect(Min(Lower("a"))));
        Assert.Equal("MAX(LOWER(`a`))", GetMySqlSelect(Max(Lower("a"))));
        Assert.Equal("GROUPING(`a`, `b`)", GetMySqlSelect(Grouping(Column("a"), Column("b"))));
        Assert.Equal("CHAR_LENGTH(LOWER(`a`))", GetMySqlSelect(Length(Lower("a"))));
        Assert.Equal("LOWER(`a`)", GetMySqlSelect(Lower("a")));
        Assert.Equal("TRIM(LOWER(`a`))", GetMySqlSelect(Trim(Lower("a"))));
        Assert.Equal("ABS(SUM(`a`))", GetMySqlSelect(Abs(Sum("a"))));
        Assert.Equal("ROUND(`a`, 2)", GetMySqlSelect(Round("a", 2)));
        Assert.Equal("COUNT()", GetMySqlSelect(Aggregate("COUNT")));
        Assert.Equal("MEDIAN(`a`, `b`)", GetMySqlSelect(Aggregate("MEDIAN", Column("a"), Column("b"))));
        Assert.Equal("a + 1", GetMySqlSelect(Raw("a + 1")));
    }

    /// <summary>
    /// Checks that the arithmetic accepts column names, expressions and values on either side.
    /// </summary>
    [Fact]
    public void ArithmeticAcceptsColumnsExpressionsAndValues()
    {
        Assert.Equal("`a` + `b`", GetMySqlSelect(Add("a", "b")));
        Assert.Equal("SUM(`a`) + `b`", GetMySqlSelect(Add(Sum("a"), "b")));
        Assert.Equal("SUM(`a`) + @p0", GetMySqlSelect(Add(Sum("a"), 1)));
        Assert.Equal("`a` - @p0", GetMySqlSelect(Subtract("a", 1)));
        Assert.Equal("SUM(`a`) - `b`", GetMySqlSelect(Subtract(Sum("a"), "b")));
        Assert.Equal("SUM(`a`) - @p0", GetMySqlSelect(Subtract(Sum("a"), 1)));
        Assert.Equal("`a` * @p0", GetMySqlSelect(Multiply("a", 2)));
        Assert.Equal("SUM(`a`) * `b`", GetMySqlSelect(Multiply(Sum("a"), "b")));
        Assert.Equal("`a` / `b`", GetMySqlSelect(Divide("a", "b")));
        Assert.Equal("SUM(`a`) / `b`", GetMySqlSelect(Divide(Sum("a"), "b")));

        //a destra un'espressione resta com'è, un numero con o senza null diventa un parametro
        int? missing = null;
        Assert.Equal("`a` + LOWER(`b`)", GetMySqlSelect(Add("a", Lower("b"))));
        Assert.Equal("SUM(`a`) / SUM(`b`)", GetMySqlSelect(Divide(Sum("a"), Sum("b"))));
        Assert.Equal("`a` * @p0", GetMySqlSelect(Multiply("a", 2.5m)));
        Assert.Equal("`a` - @p0", GetMySqlSelect(Subtract("a", missing)));
        Assert.Equal("SUM(`a`) + @p0", GetMySqlSelect(Add(Sum("a"), missing)));
    }

    /// <summary>
    /// Checks that the window functions accept an expression or a column name, with or without a window, and the windows can be built from the static helpers.
    /// </summary>
    [Fact]
    public void WindowFunctionsAcceptExpressionsColumnNamesAndStaticWindows()
    {
        Assert.Equal("RANK() OVER (ORDER BY `d` ASC)", GetMySqlSelect(RankOver(OrderBy("d"))));
        Assert.Equal("RANK() OVER ()", GetMySqlSelect(RankOver()));
        Assert.Equal("DENSE_RANK() OVER ()", GetMySqlSelect(DenseRankOver()));
        Assert.Equal("PERCENT_RANK() OVER ()", GetMySqlSelect(PercentRankOver()));
        Assert.Equal("CUME_DIST() OVER ()", GetMySqlSelect(CumeDistOver()));
        Assert.Equal("FIRST_VALUE(`a`) OVER (ORDER BY `d` ASC)", GetMySqlSelect(FirstValueOver("a", OrderBy("d"))));
        Assert.Equal("FIRST_VALUE(LOWER(`a`)) OVER (ORDER BY `d` ASC)", GetMySqlSelect(FirstValueOver(Lower("a"), OrderBy("d"))));
        Assert.Equal("LAST_VALUE(`a`) OVER (ORDER BY `d` ASC)", GetMySqlSelect(LastValueOver("a", OrderBy("d"))));
        Assert.Equal("LAST_VALUE(LOWER(`a`)) OVER (ORDER BY `d` ASC)", GetMySqlSelect(LastValueOver(Lower("a"), OrderBy("d"))));
        Assert.Equal("ROW_NUMBER() OVER (ORDER BY `d` ASC)", GetMySqlSelect(WindowFunction("ROW_NUMBER", OrderBy("d"))));
        Assert.Equal("NTH_VALUE(`a`, `b`) OVER (ORDER BY `d` ASC)", GetMySqlSelect(WindowFunction("NTH_VALUE", OrderBy("d"), Column("a"), Column("b"))));
        Assert.Equal("SUM(`t`) OVER (PARTITION BY `u`, `v` ORDER BY `d` DESC ROWS BETWEEN 1 PRECEDING AND 2 FOLLOWING)",
            GetMySqlSelect(Sum("t").Over(PartitionBy(Column("u"), Column("v")).OrderBy("d", SortDirection.Descending).Rows(WindowFrameBound.Preceding(1), WindowFrameBound.Following(2)))));
        Assert.Equal("SUM(`t`) OVER (ORDER BY `d` DESC)", GetMySqlSelect(Sum("t").Over(OrderBy(Column("d"), SortDirection.Descending))));
        Assert.Equal("SUM(`t`) OVER (ROWS BETWEEN UNBOUNDED PRECEDING AND CURRENT ROW)", GetMySqlSelect(Sum("t").Over(Rows(WindowFrameBound.UnboundedPreceding, WindowFrameBound.CurrentRow))));
        Assert.Equal("SUM(`t`) OVER (ORDER BY `d` ASC RANGE BETWEEN CURRENT ROW AND UNBOUNDED FOLLOWING)", GetMySqlSelect(Sum("t").Over(OrderBy("d").Range(WindowFrameBound.CurrentRow, WindowFrameBound.UnboundedFollowing))));
        Assert.Equal("SUM(`t`) OVER (RANGE BETWEEN CURRENT ROW AND CURRENT ROW)", GetMySqlSelect(Sum("t").Over(Range(WindowFrameBound.CurrentRow, WindowFrameBound.CurrentRow))));
    }

    /// <summary>
    /// Checks that a simple CASE accepts an expression as its operand, and an aliased expression is written as the expression it wraps.
    /// </summary>
    [Fact]
    public void SimpleCaseAcceptsAnExpressionAndAnAliasWritesTheExpression()
    {
        Assert.Equal("CASE LOWER(`s`) WHEN @p0 THEN @p1 END", GetMySqlSelect(Case(Lower("s")).When("a", "A")));
        Assert.Equal("SELECT LOWER(`s`) AS `x` FROM `t`", GetMySql(new SelectQuery().Select(Lower("s").As("x")).From("t")));
    }
}
