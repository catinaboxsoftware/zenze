using System;
using Xunit;
using Zenze.Providers.MySql;
using Zenze.Providers.PostgreSql;
using Zenze.Queries.Expressions;
using Zenze.Queries.Mapping;
using Zenze.Queries.Statements;
using Zenze.TestFixtures;

namespace Zenze.Tests;

/// <summary>
/// Protects mapped column qualification and value conversion through the column interfaces
/// </summary>
public sealed class ColumnMapExpressionTests
{
    /// <summary>
    /// Preserves table aliases in column overloads while accepting ordinary SQL expressions
    /// </summary>
    [Fact]
    public void QualifiesColumnsInFunctionsAggregatesAndWindows()
    {
        FixtureTableMap table = new("t", "shop");
        ColumnMapBase column = table.Id;
        ColumnMapBase[] columns = [column, table.Name];
        WindowSpec window = WindowSpec.Empty;
        (ISqlExpression Expression, string Sql)[] cases =
        [
            (SqlExpression.Count(column, true), "COUNT(DISTINCT `t`.`id`)"),
            (SqlExpression.Sum(column, true), "SUM(DISTINCT `t`.`id`)"),
            (SqlExpression.Avg(column), "AVG(`t`.`id`)"),
            (SqlExpression.Min(column), "MIN(`t`.`id`)"),
            (SqlExpression.Max(column), "MAX(`t`.`id`)"),
            (SqlExpression.Length(column), "CHAR_LENGTH(`t`.`id`)"),
            (SqlExpression.Upper(column), "UPPER(`t`.`id`)"),
            (SqlExpression.Lower(column), "LOWER(`t`.`id`)"),
            (SqlExpression.Trim(column), "TRIM(`t`.`id`)"),
            (SqlExpression.Abs(column), "ABS(`t`.`id`)"),
            (SqlExpression.Round(column, 2), "ROUND(`t`.`id`, 2)"),
            (SqlExpression.Substring(column, 2, 3), "SUBSTRING(`t`.`id`, 2, 3)"),
            (SqlExpression.Cast(column, "CHAR"), "CAST(`t`.`id` AS CHAR)"),
            (SqlExpression.Grouping(columns), "GROUPING(`t`.`id`, `t`.`name`)"),
            (SqlExpression.Concat(columns), "CONCAT(`t`.`id`, `t`.`name`)"),
            (SqlExpression.Func("custom", columns), "custom(`t`.`id`, `t`.`name`)"),
            (SqlExpression.Aggregate("custom", columns), "custom(`t`.`id`, `t`.`name`)"),
            (SqlExpression.WindowFunction("custom", window, columns), "custom(`t`.`id`, `t`.`name`) OVER ()"),
            (SqlExpression.FirstValueOver(column, window), "FIRST_VALUE(`t`.`id`) OVER ()"),
            (SqlExpression.LastValueOver(column, window), "LAST_VALUE(`t`.`id`) OVER ()"),
            (SqlExpression.NthValueOver(column, 2, window), "NTH_VALUE(`t`.`id`, 2) OVER ()"),
            (SqlExpression.LagOver(table.Id, window), "LAG(`t`.`id`, 1) OVER ()"),
            (SqlExpression.LagOver(table.Id, window, 2), "LAG(`t`.`id`, 2) OVER ()"),
            (SqlExpression.LeadOver(table.Id, window, 2), "LEAD(`t`.`id`, 2) OVER ()"),
            (SqlExpression.LagOver(table.Id, window, defaultValue: 0), "LAG(`t`.`id`, 1, @p0) OVER ()"),
            (SqlExpression.LeadOver(table.Id, window, defaultValue: 0), "LEAD(`t`.`id`, 1, @p0) OVER ()"),
            (SqlExpression.LeadOver(table.Id, window), "LEAD(`t`.`id`, 1) OVER ()"),
            (SqlExpression.Sum(SqlExpression.Multiply(table.Id, 2)), "SUM(`t`.`id` * @p0)"),
            (SqlExpression.Concat(), "CONCAT()")
        ];
        foreach ((ISqlExpression expression, string sql) in cases)
        {
            Assert.Equal("SELECT " + sql, new SelectQuery().Select(expression).GetQuery(MySqlDialect.Instance).query);
        }
        Assert.Throws<ArgumentException>(() => SqlExpression.Grouping(Array.Empty<ColumnMapBase>()));
    }

    /// <summary>
    /// Converts enum fallback and comparison values through the typed column interface before applying dialect casts
    /// </summary>
    [Fact]
    public void ConvertsTypedColumnValuesInFunctionsAndWindowDefaults()
    {
        FixtureTableMap table = new("t", "tenant");
        ColumnMap<FixtureEnums.Status> status = new ColumnMap<FixtureEnums.Status>(table, "status", FixtureEnums.GetDbValue, "status");
        ISqlExpression[] expressions =
        [
            SqlExpression.Coalesce(status, FixtureEnums.Status.Published),
            SqlExpression.NullIf(status, FixtureEnums.Status.Published),
            SqlExpression.LagOver(status, WindowSpec.Empty, 1, FixtureEnums.Status.Published),
            SqlExpression.LeadOver(status, WindowSpec.Empty, 1, FixtureEnums.Status.Published),
            SqlExpression.LagOver(status, WindowSpec.Empty, defaultValue: FixtureEnums.Status.Published),
            SqlExpression.LeadOver(status, WindowSpec.Empty, defaultValue: FixtureEnums.Status.Published)
        ];
        foreach (ISqlExpression expression in expressions)
        {
            SelectQuery selectQuery = new SelectQuery().Select(expression);
            (string sql, var parameters) = selectQuery.GetQuery(PostgreSqlDialect.Instance);
            Assert.Contains("CAST(@p0 AS \"tenant\".status)", sql);
            Assert.Equal("published", parameters["@p0"]);
            Assert.DoesNotContain("CAST(", selectQuery.GetQuery(MySqlDialect.Instance).query);
        }
        ColumnMap<string?> notes = table.Notes;
        Assert.Equal("SELECT COALESCE(`t`.`notes`, @p0)", new SelectQuery().Select(SqlExpression.Coalesce(notes, (string?[]?)null)).GetQuery(MySqlDialect.Instance).query);
    }

    /// <summary>
    /// Accepts typed column interfaces in single-row inserts, multi-row inserts and updates
    /// </summary>
    [Fact]
    public void WritesValuesThroughTypedColumnInterfaces()
    {
        FixtureTableMap table = new();
        ColumnMap<FixtureEnums.Status> status = table.Status;
        (string insertSql, var insertParameters) = new InsertQuery().Into(table).Value(status, FixtureEnums.Status.Published).GetQuery(MySqlDialect.Instance);
        Assert.Equal("INSERT INTO `template` (`status`) VALUES (@p0)", insertSql);
        Assert.Equal("published", insertParameters["@p0"]);
        Assert.Equal("INSERT INTO `template` (`status`) VALUES (@p0), (@p1)", new InsertQuery().Into(table).Rows(new[] { FixtureEnums.Status.Draft, FixtureEnums.Status.Published }, (row, value) => row.Value(status, value)).GetQuery(MySqlDialect.Instance).query);
        (string updateSql, var updateParameters) = new UpdateQuery().Update(table).Set(status, FixtureEnums.Status.Published).WithoutWhere().GetQuery(MySqlDialect.Instance);
        Assert.Equal("UPDATE `template` SET `status` = @p0", updateSql);
        Assert.Equal("published", updateParameters["@p0"]);
    }
}
