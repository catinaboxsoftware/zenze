using System;
using Xunit;
using Zenze.Providers.MySql;
using Zenze.Queries.Clauses;
using Zenze.Queries.Expressions;
using Zenze.Queries.Predicates;
using Zenze.Queries.Statements;
using static Zenze.Queries.Expressions.SqlExpression;
using static Zenze.Queries.Expressions.SqlWindow;
using static Zenze.Tests.Support.Sql;

namespace Zenze.Tests;

/// <summary>
/// Protects the SQL written for expressions: functions, dialect-specific functions, CASE, arithmetic and window functions.
/// </summary>
public sealed class ExpressionTests
{
    /// <summary>
    /// Gets the MySQL text of an expression used as a selected column
    /// </summary>
    private static string GetMySqlSelect(ISqlExpression expression) => GetMySql(new SelectQuery().Select(expression).From("t"))["SELECT ".Length..^" FROM `t`".Length];

    /// <summary>
    /// Gets the standard SQL text of an expression used as a selected column
    /// </summary>
    private static string GetAnsiSqlSelect(ISqlExpression expression) => GetAnsiSql(new SelectQuery().Select(expression).From("t"))["SELECT ".Length..^" FROM \"t\"".Length];

    /// <summary>
    /// Checks the aggregate functions, with and without DISTINCT.
    /// </summary>
    [Fact]
    public void Aggregates()
    {
        Assert.Equal("COUNT(*)", GetMySqlSelect(Count()));
        Assert.Equal("COUNT(DISTINCT `u`)", GetMySqlSelect(Count("u", distinct: true)));
        Assert.Equal("SUM(`a`)", GetMySqlSelect(Sum("a")));
        Assert.Equal("AVG(DISTINCT `a`)", GetMySqlSelect(Avg("a", distinct: true)));
        Assert.Equal("MIN(`a`)", GetMySqlSelect(Min("a")));
        Assert.Equal("MAX(`a`)", GetMySqlSelect(Max("a")));
        Assert.Equal("STDDEV_SAMP(`a`)", GetMySqlSelect(Aggregate("STDDEV_SAMP", "a")));
    }

    /// <summary>
    /// Checks that scalar functions and value arguments.
    /// </summary>
    [Fact]
    public void ScalarFunctionsAndValueArguments()
    {
        Assert.Equal("COALESCE(`a`, @p0)", GetMySqlSelect(Coalesce("a", "x")));
        Assert.Equal("COALESCE(`a`, `b`, @p0)", GetMySqlSelect(Coalesce("a", Column("b"), 0)));
        Assert.Equal("NULLIF(`a`, @p0)", GetMySqlSelect(NullIf("a", "")));
        Assert.Equal("UPPER(TRIM(`a`))", GetMySqlSelect(Upper(Trim("a"))));
        Assert.Equal("ABS(`a`)", GetMySqlSelect(Abs("a")));
        Assert.Equal("ROUND(AVG(`a`), 2)", GetMySqlSelect(Round(Avg("a"), 2)));
        Assert.Equal("MOD(`a`, @p0)", GetMySqlSelect(Mod("a", 2)));
        Assert.Equal("MOD(`a`, `b`)", GetMySqlSelect(Mod("a", "b")));
        Assert.Equal("CAST(`a` AS DECIMAL(10, 2))", GetMySqlSelect(Cast("a", "DECIMAL(10, 2)")));
        Assert.Equal("NOW()", GetMySqlSelect(Func("NOW")));
        Assert.Equal("GREATEST(`a`, `b`)", GetMySqlSelect(Func("GREATEST", "a", "b")));
        Assert.Equal("IFNULL(`a`, @p0)", GetMySqlSelect(Func("IFNULL", Column("a"), Value("x"))));
    }

    /// <summary>
    /// Checks that dialect specific functions.
    /// </summary>
    [Fact]
    public void DialectSpecificFunctions()
    {
        Assert.Equal("CONCAT(`a`, @p0, `b`)", GetMySqlSelect(Concat(Column("a"), Value(" "), Column("b"))));
        Assert.Equal("(\"a\" || @p0 || \"b\")", GetAnsiSqlSelect(Concat(Column("a"), Value(" "), Column("b"))));
        Assert.Equal("CHAR_LENGTH(`a`)", GetMySqlSelect(Length("a")));
        Assert.Equal("SUBSTRING(`a`, 1, 3)", GetMySqlSelect(Substring("a", 1, 3)));
        Assert.Equal("SUBSTRING(\"a\" FROM 1 FOR 3)", GetAnsiSqlSelect(Substring("a", 1, 3)));
        Assert.Equal("SUBSTRING(\"a\" FROM 4)", GetAnsiSqlSelect(Substring("a", 4)));
        Assert.Equal("CURRENT_TIMESTAMP", GetMySqlSelect(CurrentTimestamp()));
    }

    /// <summary>
    /// Checks that mysql extension functions.
    /// </summary>
    [Fact]
    public void MySqlExtensionFunctions()
    {
        Assert.Equal("JSON_EXTRACT(`d`, @p0)", GetMySqlSelect(SqlExpression.JsonExtract("d", "$.city")));
        Assert.Equal("DATE_FORMAT(`d`, @p0)", GetMySqlSelect(SqlExpression.DateFormat("d", "%Y-%m")));
        Assert.Equal("GROUP_CONCAT(DISTINCT `n` ORDER BY `n` ASC SEPARATOR ''', \\\\ ')",
            GetMySqlSelect(SqlExpression.GroupConcat("n", distinct: true).OrderBy("n").Separator("', \\ ")));
    }

    /// <summary>
    /// Checks that invalid names are rejected.
    /// </summary>
    [Fact]
    public void InvalidNamesAreRejected()
    {
        Assert.Throws<ArgumentException>(() => Func("COUNT(*); DROP TABLE x; --", "a"));
        Assert.Throws<ArgumentException>(() => Cast("a", "INT); DROP TABLE x; --"));
        Assert.Equal("CAST(`a` AS audit.\"OrderStatus\"[])", GetMySqlSelect(Cast("a", "audit.\"OrderStatus\"[]")));
        Assert.Throws<ArgumentException>(() => Cast("a", "\"x\"); DROP TABLE x; --"));
        Assert.Throws<ArgumentException>(() => Cast("a", "\"a\\\".\"), 1); DROP TABLE t; -- \""));
        Assert.Equal("my_schema.fn(`a`)", GetMySqlSelect(Func("my_schema.fn", "a")));
    }

    /// <summary>
    /// Checks that arithmetic adds parentheses only for nested operations.
    /// </summary>
    [Fact]
    public void ArithmeticAddsParenthesesOnlyForNestedOperations()
    {
        Assert.Equal("`p` * `q`", GetMySqlSelect(Multiply("p", "q")));
        Assert.Equal("(`p` - `d`) * @p0", GetMySqlSelect(Multiply(Subtract("p", "d"), 1.22m)));
        Assert.Equal("`a` / (`b` + (`c` - `d`))", GetMySqlSelect(Divide("a", Add("b", Subtract("c", "d")))));
        Assert.Equal("SUM(`p` * `q`)", GetMySqlSelect(Sum(Multiply("p", "q"))));
        Assert.Equal("SUM(`t`) / COUNT(*)", GetMySqlSelect(Divide(Sum("t"), Count())));
    }

    /// <summary>
    /// Checks that searched and simple case.
    /// </summary>
    [Fact]
    public void SearchedAndSimpleCase()
    {
        Assert.Equal("CASE WHEN `t` > @p0 AND `p` IS NOT NULL THEN @p1 WHEN `s` = @p2 THEN `t` ELSE @p3 END",
            GetMySqlSelect(Case()
                .When(w => w.AddComparison("t", 100, Operator.GreaterThan).AddIsNotNull("p"), "big")
                .When("s", "paid", Column("t"))
                .Else(0)));
        Assert.Equal("CASE `s` WHEN @p0 THEN @p1 WHEN @p2 THEN @p3 END",
            GetMySqlSelect(Case("s").When("paid", "Pagato").When("sent", "Spedito")));
        Assert.Throws<InvalidOperationException>(() => GetMySqlSelect(Case()));
    }

    /// <summary>
    /// Checks that If is written as a searched CASE with one branch and ELSE, from a collection or a lambda.
    /// </summary>
    [Fact]
    public void IfIsWrittenAsCase()
    {
        Assert.Equal("CASE WHEN `t` > @p0 THEN @p1 ELSE `t` END",
            GetMySqlSelect(If(new PredicateCollection().AddComparison("t", 100, Operator.GreaterThan), "big", Column("t"))));
        Assert.Equal("CASE WHEN `p` IS NULL THEN @p0 ELSE @p1 END",
            GetMySqlSelect(If(w => w.AddIsNull("p"), 0, 1)));
        Assert.Throws<ArgumentException>(() => If(new PredicateCollection(), 0, 1));
    }

    /// <summary>
    /// Checks that window functions.
    /// </summary>
    [Fact]
    public void WindowFunctions()
    {
        Assert.Equal("ROW_NUMBER() OVER (PARTITION BY `u` ORDER BY `d` DESC)", GetMySqlSelect(RowNumberOver(PartitionBy("u").OrderBy("d", SortDirection.Descending))));
        Assert.Equal("ROW_NUMBER() OVER ()", GetMySqlSelect(RowNumberOver()));
        Assert.Equal("SUM(`t`) OVER (PARTITION BY `u`)", GetMySqlSelect(Sum("t").Over(PartitionBy("u"))));
        Assert.Equal("COUNT(*) OVER ()", GetMySqlSelect(Count().Over()));
        Assert.Equal("AVG(`t`) OVER (ORDER BY `d` ASC ROWS BETWEEN 6 PRECEDING AND CURRENT ROW)",
            GetMySqlSelect(Avg("t").Over(OrderBy("d").Rows(WindowFrameBound.Preceding(6), WindowFrameBound.CurrentRow))));
        Assert.Equal("LAG(`t`, 1) OVER (ORDER BY `d` ASC)", GetMySqlSelect(LagOver("t", OrderBy("d"))));
        Assert.Equal("LEAD(`t`, 2, @p0) OVER (ORDER BY `d` ASC)", GetMySqlSelect(LeadOver("t", OrderBy("d"), 2, 0)));
        Assert.Equal("NTILE(4) OVER (ORDER BY `t` ASC)", GetMySqlSelect(NtileOver(4, OrderBy("t"))));
        Assert.Equal("NTH_VALUE(`t`, 2) OVER (ORDER BY `d` ASC)", GetMySqlSelect(NthValueOver("t", 2, OrderBy("d"))));
        Assert.Equal("MY_FN(`a`) OVER (ORDER BY `d` ASC)", GetMySqlSelect(WindowFunction("MY_FN", OrderBy("d"), "a")));
        Assert.Throws<ArgumentOutOfRangeException>(() => WindowFrameBound.Preceding(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => NtileOver(0));
    }

    /// <summary>
    /// Checks that window specs are immutable.
    /// </summary>
    [Fact]
    public void WindowSpecsAreImmutable()
    {
        var byUser = PartitionBy("u");
        var ordered = byUser.OrderBy("d");
        Assert.Empty(byUser.OrderByItems);
        Assert.Single(ordered.OrderByItems);
    }

    /// <summary>
    /// Checks that expressions in group by and order by.
    /// </summary>
    [Fact]
    public void ExpressionsInGroupByAndOrderBy() => Assert.Equal("SELECT * FROM `t` GROUP BY YEAR(`d`) ORDER BY COUNT(*) DESC", GetMySql(new SelectQuery().From("t").GroupBy(Func("YEAR", "d")).OrderBy(Count(), SortDirection.Descending)));

    /// <summary>
    /// Checks that an integer is written as a literal, signed or unsigned, also as the values of an IN list, without parameters.
    /// </summary>
    [Fact]
    public void IntWritesLiteralsWithoutParameters()
    {
        Assert.Equal("0", GetMySqlSelect(Int(0)));
        Assert.Equal("-9223372036854775808", GetMySqlSelect(Int(long.MinValue)));
        Assert.Equal("4294967295", GetMySqlSelect(Int(uint.MaxValue)));
        SelectQuery query = new SelectQuery().Select("a").From("t").Where(new PredicateCollection().AddComparison(Column("a"), new ISqlExpression[] { Int(1), Int(uint.MaxValue) }, Operator.In));
        Assert.Equal("SELECT `a` FROM `t` WHERE `a` IN (1, 4294967295)", GetMySql(query));
    }
}
