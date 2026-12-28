using System;
using System.Collections.Generic;
using Xunit;
using Zenze.Providers.MariaDb;
using Zenze.Providers.MySql;
using Zenze.Providers.PostgreSql;
using Zenze.Providers.Sqlite;
using Zenze.Queries.Dialects;
using Zenze.Queries.Expressions;
using Zenze.Queries.Predicates;
using Zenze.Queries.Statements;
using Zenze.TestFixtures;
using Zenze.Tests.Support;

namespace Zenze.Tests;

/// <summary>
/// Checks the functions every database writes in its own syntax: the parts of a date, the conversions to portable types and the LIKE ignoring case
/// </summary>
public sealed class PortableFunctionTests
{
    /// <summary>
    /// Holds the dialects under test, with a name for the messages
    /// </summary>
    private static readonly (string Name, SqlDialectBase Dialect)[] _dialects = [("MySQL", MySqlDialect.Instance), ("MariaDB", MariaDbDialect.Instance), ("PostgreSQL", PostgreSqlDialect.Instance), ("SQLite", SqliteDialect.Instance)];

    /// <summary>
    /// Checks that the parts of a date are the functions of MySQL and MariaDB, EXTRACT converted to integer in PostgreSQL and strftime converted to integer in SQLite
    /// </summary>
    [Fact]
    public void WritesThePartsOfADateForEachDatabase()
    {
        (string Function, ISqlExpression Expression)[] parts = [("YEAR", SqlExpression.Year("t.d")), ("MONTH", SqlExpression.Month("t.d")), ("DAY", SqlExpression.Day("t.d")), ("HOUR", SqlExpression.Hour("t.d")), ("MINUTE", SqlExpression.Minute("t.d")), ("SECOND", SqlExpression.Second("t.d"))];
        string[] sqliteFormats = ["%Y", "%m", "%d", "%H", "%M", "%S"];
        for (int index = 0; index < parts.Length; index++)
        {
            string function = parts[index].Function;
            SelectQuery query = new SelectQuery().Select(parts[index].Expression).From("t");
            Assert.Equal($"SELECT {function}(`t`.`d`) FROM `t`", query.GetQuery(MySqlDialect.Instance).query);
            Assert.Equal($"SELECT {function}(`t`.`d`) FROM `t`", query.GetQuery(MariaDbDialect.Instance).query);
            string extract = function == "SECOND" ? "CAST(FLOOR(EXTRACT(SECOND FROM \"t\".\"d\")) AS integer)" : $"CAST(EXTRACT({function} FROM \"t\".\"d\") AS integer)";
            Assert.Equal($"SELECT {extract} FROM \"t\"", query.GetQuery(PostgreSqlDialect.Instance).query);
            Assert.Equal($"SELECT CAST(strftime('{sqliteFormats[index]}', \"t\".\"d\") AS INTEGER) FROM \"t\"", query.GetQuery(SqliteDialect.Instance).query);
        }
    }

    /// <summary>
    /// Checks that the overloads on a mapped column and on an expression write the same part as the one on a column name
    /// </summary>
    [Fact]
    public void WritesThePartsOfADateOnColumnsAndExpressions()
    {
        FixtureTableMap t = new("t");
        string byName = new SelectQuery().Select(SqlExpression.Year("t.created_at")).From(t).GetQuery(MySqlDialect.Instance).query;
        Assert.Equal(byName, new SelectQuery().Select(SqlExpression.Year(t.CreatedAt)).From(t).GetQuery(MySqlDialect.Instance).query);
        Assert.Equal(byName, new SelectQuery().Select(SqlExpression.Year((ISqlExpression)t.CreatedAt)).From(t).GetQuery(MySqlDialect.Instance).query);
        Assert.Equal("SELECT MONTH(`t`.`created_at`), DAY(`t`.`created_at`), HOUR(`t`.`created_at`), MINUTE(`t`.`created_at`), SECOND(`t`.`created_at`) FROM `template` AS `t`", new SelectQuery().Select(SqlExpression.Month(t.CreatedAt), SqlExpression.Day(t.CreatedAt), SqlExpression.Hour(t.CreatedAt), SqlExpression.Minute(t.CreatedAt), SqlExpression.Second(t.CreatedAt)).From(t).GetQuery(MySqlDialect.Instance).query);
    }

    /// <summary>
    /// Checks that a cast to a portable type is written with the type name of each database, and dates in SQLite with its date functions
    /// </summary>
    [Fact]
    public void WritesCastsToPortableTypesForEachDatabase()
    {
        Dictionary<string, string[]> expected = new()
        {
            ["MySQL"] = ["CAST(`t`.`x` AS CHAR)", "CAST(`t`.`x` AS SIGNED)", "CAST(`t`.`x` AS DECIMAL(65, 30))", "CAST(`t`.`x` AS DATE)", "CAST(`t`.`x` AS DATETIME)"],
            ["MariaDB"] = ["CAST(`t`.`x` AS CHAR)", "CAST(`t`.`x` AS SIGNED)", "CAST(`t`.`x` AS DECIMAL(65, 30))", "CAST(`t`.`x` AS DATE)", "CAST(`t`.`x` AS DATETIME)"],
            ["PostgreSQL"] = ["CAST(\"t\".\"x\" AS text)", "CAST(\"t\".\"x\" AS bigint)", "CAST(\"t\".\"x\" AS numeric)", "CAST(\"t\".\"x\" AS date)", "CAST(\"t\".\"x\" AS timestamp)"],
            ["SQLite"] = ["CAST(\"t\".\"x\" AS TEXT)", "CAST(\"t\".\"x\" AS INTEGER)", "CAST(\"t\".\"x\" AS NUMERIC)", "date(\"t\".\"x\")", "datetime(\"t\".\"x\")"]
        };
        SqlDataType[] types = [SqlDataType.Text, SqlDataType.Integer, SqlDataType.Decimal, SqlDataType.Date, SqlDataType.DateTime];
        foreach ((string name, SqlDialectBase dialect) in _dialects)
        {
            for (int index = 0; index < types.Length; index++)
            {
                string sql = new SelectQuery().Select(SqlExpression.Cast("t.x", types[index])).From("t").GetQuery(dialect).query;
                Assert.Equal($"SELECT {expected[name][index]} FROM {(name is "MySQL" or "MariaDB" ? "`t`" : "\"t\"")}", sql);
            }
        }
    }

    /// <summary>
    /// Checks that the casts on a mapped column and on an expression, and the standard dialect, use the same type names; an invalid type is refused
    /// </summary>
    [Fact]
    public void CastsColumnsAndExpressionsToPortableTypes()
    {
        FixtureTableMap t = new("t");
        Assert.Equal("SELECT CAST(`t`.`id` AS CHAR) FROM `template` AS `t`", new SelectQuery().Select(SqlExpression.Cast(t.Id, SqlDataType.Text)).From(t).GetQuery(MySqlDialect.Instance).query);
        Assert.Equal("SELECT CAST(`t`.`id` AS CHAR) FROM `template` AS `t`", new SelectQuery().Select(SqlExpression.Cast((ISqlExpression)t.Id, SqlDataType.Text)).From(t).GetQuery(MySqlDialect.Instance).query);
        Assert.Equal("SELECT CAST(\"t\".\"x\" AS bigint) FROM \"t\"", new SelectQuery().Select(SqlExpression.Cast("t.x", SqlDataType.Integer)).From("t").GetQuery(AnsiSqlDialect.Instance).query);
        Assert.Throws<ArgumentOutOfRangeException>(() => new SelectQuery().Select(SqlExpression.Cast("t.x", (SqlDataType)99)).From("t").GetQuery(MySqlDialect.Instance));
    }

    /// <summary>
    /// Checks that a subquery in SELECT or WHERE refers to the alias of the outer query: a column name qualified with the outer alias is written as it is
    /// </summary>
    [Fact]
    public void WritesCorrelatedSubqueriesWithTheAliasOfTheOuterQuery()
    {
        SelectQuery inner = new SelectQuery().Select(SqlExpression.Min("r.relatedTaskId")).From("task_relation", "r").Where(new PredicateCollection().AddRelation("r.taskId", "t.taskId"));
        SelectQuery outer = new SelectQuery().Select(SqlExpression.Subquery(inner)).From("task", "t").Where(new PredicateCollection().AddExists(new SelectQuery().Select("x.id").From("x").Where(new PredicateCollection().AddRelation("x.taskId", "t.taskId"))));
        Assert.Equal("SELECT (SELECT MIN(`r`.`relatedTaskId`) FROM `task_relation` AS `r` WHERE `r`.`taskId` = `t`.`taskId`) FROM `task` AS `t` WHERE EXISTS (SELECT `x`.`id` FROM `x` WHERE `x`.`taskId` = `t`.`taskId`)", outer.GetQuery(MySqlDialect.Instance).query);
    }
}
