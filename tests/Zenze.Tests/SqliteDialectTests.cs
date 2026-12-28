using System;
using Xunit;
using Zenze.Providers.Sqlite;
using Zenze.Queries.Expressions;
using Zenze.Queries.Predicates;
using Zenze.Queries.Statements;

namespace Zenze.Tests;

/// <summary>
/// Protects the SQL that SQLite writes differently from the standard: the paging with LIMIT -1, the INSERT ... SELECT with a conflict clause,
/// the queries combined by UNION, the string functions, the decimal parameters and the literals; locks, ROLLUP, CUBE, GROUPING SETS, INTERSECT ALL and EXCEPT ALL are refused.
/// </summary>
public sealed class SqliteDialectTests
{
    /// <summary>
    /// Checks that paging, upsert, RETURNING, functions and set operations are written in the SQLite syntax; decimals are passed as doubles, GUIDs and times are written as the driver writes them.
    /// </summary>
    [Fact]
    public void WritesTheSqliteSyntax()
    {
        Assert.Equal("SELECT \"id\" FROM \"users\" LIMIT 10 OFFSET 20", new SelectQuery().Select("id").From("users").Limit(10).Offset(20).GetQuery(SqliteDialect.Instance).query);
        Assert.Equal("SELECT \"id\" FROM \"users\" LIMIT -1 OFFSET 20", new SelectQuery().Select("id").From("users").Offset(20).GetQuery(SqliteDialect.Instance).query);
        Assert.Equal("INSERT INTO \"users\" (\"id\", \"email\") VALUES (@p0, @p1) ON CONFLICT (\"id\") DO UPDATE SET \"email\" = EXCLUDED.\"email\" RETURNING \"id\"", new InsertQuery().Into("users").Values(("id", 1), ("email", "a")).OnConflictUpdate(["id"], "email").Returning("id").GetQuery(SqliteDialect.Instance).query);

        //scrivo la query di un INSERT con conflitto come sottoquery con WHERE TRUE, perché SQLite leggerebbe ON CONFLICT come condizione di una join
        Assert.Equal("INSERT INTO \"users\" (\"id\") SELECT * FROM (SELECT \"id\" FROM \"staging\") WHERE TRUE ON CONFLICT (\"id\") DO NOTHING", new InsertQuery().Into("users").Select(new SelectQuery().Select("id").From("staging"), "id").OnConflictIgnore("id").GetQuery(SqliteDialect.Instance).query);
        Assert.Equal("INSERT INTO \"users\" (\"id\") SELECT \"id\" FROM \"staging\"", new InsertQuery().Into("users").Select(new SelectQuery().Select("id").From("staging"), "id").GetQuery(SqliteDialect.Instance).query);

        Assert.Equal("SELECT LENGTH(\"name\"), SUBSTR(\"name\", 1, 3), MOD(\"id\", @p0), (\"name\" || \"surname\") FROM \"users\"", new SelectQuery().Select(SqlExpression.Length("name"), SqlExpression.Substring("name", 1, 3), SqlExpression.Mod("id", 2), SqlExpression.Concat("name", "surname")).From("users").GetQuery(SqliteDialect.Instance).query);
        Assert.Equal("SELECT \"id\" FROM \"a\" UNION ALL SELECT * FROM (SELECT \"id\" FROM \"b\")", new SelectQuery().Select("id").From("a").UnionAll(new SelectQuery().Select("id").From("b")).GetQuery(SqliteDialect.Instance).query);

        //passo i decimali come double, che SQLite confronta come numeri anche con le espressioni, e scrivo GUID e orari come il driver
        Assert.Equal(1.5d, new SelectQuery().From("t").Where(new PredicateCollection().AddComparison("a", 1.5m)).GetQuery(SqliteDialect.Instance).parameters["@p0"]);
        Assert.Equal("'0F8FAD5B-D9CB-469F-A165-70867728950E'", SqliteDialect.Instance.WrapValue(new Guid("0f8fad5b-d9cb-469f-a165-70867728950e")));
        Assert.Equal("'10:00:00.5000000'", SqliteDialect.Instance.WrapValue(new TimeOnly(10, 0, 0, 500)));
        Assert.Equal("'10:20:30'", SqliteDialect.Instance.WrapValue(new TimeOnly(10, 20, 30)));
    }

    /// <summary>
    /// Checks that the clauses SQLite does not have are refused when the query is built.
    /// </summary>
    [Fact]
    public void RefusesWhatSqliteDoesNotHave()
    {
        Assert.Throws<NotSupportedException>(() => new SelectQuery().From("users").ForUpdate().GetQuery(SqliteDialect.Instance));
        Assert.Throws<NotSupportedException>(() => new SelectQuery().From("t").GroupBy("a").WithRollup().GetQuery(SqliteDialect.Instance));
        Assert.Throws<NotSupportedException>(() => new SelectQuery().From("t").GroupBy("a").WithCube().GetQuery(SqliteDialect.Instance));
        Assert.Throws<NotSupportedException>(() => new SelectQuery().From("t").GroupingSets(["a"], []).GetQuery(SqliteDialect.Instance));
        Assert.Throws<NotSupportedException>(() => new SelectQuery().Select(SqlExpression.Grouping("a").As("g")).From("t").GroupBy("a").GetQuery(SqliteDialect.Instance));
        Assert.Throws<NotSupportedException>(() => new SelectQuery().Select("id").From("a").IntersectAll(new SelectQuery().Select("id").From("b")).GetQuery(SqliteDialect.Instance));
    }
}
