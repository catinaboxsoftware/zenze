using System;
using Xunit;
using Zenze.Providers.MySql.Indexes;
using Zenze.Queries.Clauses;
using Zenze.Queries.Expressions;
using Zenze.Queries.Mapping;
using Zenze.Queries.Predicates;
using Zenze.Queries.Statements;
using Zenze.TestFixtures;
using Zenze.Tests.Support;
using static Zenze.Queries.Expressions.SqlExpression;
using static Zenze.Tests.Support.Sql;

namespace Zenze.Tests;

/// <summary>
/// Protects the less common paths of the query builders: the count of queries with CASE, CAST and explicit parameters, the raw clauses, the grouping sets,
/// the writes on mapped columns, the index hints and the errors of a query that is not complete.
/// </summary>
public sealed class QueryGapTests
{
    /// <summary>
    /// Checks that the count of a query is direct unless an aggregate can change the number of rows, also inside a CAST, a searched CASE and a simple CASE; explicit parameters are kept.
    /// </summary>
    [Fact]
    public void CountOfQueriesWithCastAndCaseLooksForAggregates()
    {
        SelectQuery Base(ISqlExpression column) => new SelectQuery().Select(column).From("t");
        string[] direct =
        [
            GetMySql(Base(Cast("a", "SIGNED")).CreateCountQuery()),
            GetMySql(Base(Case().When("a", 1, "x").Else("y")).CreateCountQuery()),
            GetMySql(Base(Case("s").When("a", "b").Else("c")).CreateCountQuery())
        ];
        Assert.All(direct, sql => Assert.Equal("SELECT COUNT(*) FROM `t`", sql));
        ISqlExpression[] aggregating =
        [
            Cast(Sum("a"), "SIGNED"),
            Case().When("a", 1, Sum("b")),
            Case().When("a", 1, "x").Else(Sum("b")),
            Case(Sum("s")).When(1, 2),
            Case("s").When(Sum("b"), 1),
            Case("s").When(1, Sum("b")),
            Case("s").When(1, 2).Else(Sum("b"))
        ];
        foreach (ISqlExpression column in aggregating)
        {
            Assert.Contains("count_source", GetMySql(Base(column).CreateCountQuery()));
        }

        SelectQuery withParameter = new SelectQuery().Select("a").From("t").Where(new PredicateCollection().AddRaw("a = @limit"));
        withParameter.Parameters["@limit"] = 5;
        Assert.Equal(5, withParameter.CreateCountQuery().Parameters["@limit"]);
    }

    /// <summary>
    /// Checks that grouping sets, raw GROUP BY and raw ORDER BY are written as given, and an empty column of GROUP BY or ORDER BY is refused.
    /// </summary>
    [Fact]
    public void GroupingSetsAndRawClausesAreWrittenAsGiven()
    {
        Assert.Equal("SELECT \"a\" FROM \"t\" GROUP BY GROUPING SETS ((\"a\", \"b\"), (\"a\"), ())", GetAnsiSql(new SelectQuery().Select("a").From("t").GroupingSets([Column("a"), Column("b")], [Column("a")], [])));
        Assert.Equal("SELECT `a` FROM `t` GROUP BY YEAR(d), MONTH(d) ORDER BY FIELD(s, 'x') DESC, a", GetMySql(new SelectQuery().Select("a").From("t").GroupByRaw("YEAR(d)", "MONTH(d)").OrderByRaw("FIELD(s, 'x') DESC", "a")));
        Assert.Throws<InvalidOperationException>(() => GetMySql(new SelectQuery().Select("a").From("t").OrderBy(string.Empty)));
        Assert.Throws<InvalidOperationException>(() => GetMySql(new SelectQuery().Select("a").From("t").GroupBy(string.Empty)));
    }

    /// <summary>
    /// Checks that values and columns of a mapped table are written on an INSERT, an UPDATE and a DELETE with ORDER BY, also from a column to another column of the table.
    /// </summary>
    [Fact]
    public void MappedColumnsAreWrittenOnInsertUpdateAndDelete()
    {
        FixtureTableMap t = new("t");
        FixtureTableMap plain = new();
        ColumnMap<object> idColumn = new(plain, "id");
        ColumnMap<object> nameColumn = new(plain, "name");
        Assert.Equal("INSERT INTO `template` (`id`, `name`) VALUES (@p0, @p1)", GetMySql(new InsertQuery().Into(plain).Value(idColumn, 1).Value(nameColumn, "a")));
        Assert.Equal("INSERT INTO `template` (`id`, `name`) SELECT `id`, `name` FROM `old`", GetMySql(new InsertQuery().Into(plain).Select(new SelectQuery().Select("id", "name").From("old"), plain.Id, plain.Name)));
        Assert.Throws<ArgumentException>(() => new InsertQuery().Into(plain).Select(new SelectQuery().Select("id").From("old"), Array.Empty<ColumnMapBase>()));
        Assert.Equal("INSERT INTO `template` (`name`, `id`) VALUES (@p0, `id`)", GetMySql(new InsertQuery().Into(plain).Value(plain.Name, "a").Value(plain.Id, Column("id"))));
        Assert.Equal("INSERT INTO `template` (`name`, `id`) VALUES (@p0, @p1)", GetMySql(new InsertQuery().Into(plain).Rows([1], (row, item) => row.Value("name", "a").Value("id", item))));
        Assert.Throws<ArgumentException>(() => GetMySql(new InsertQuery().Into(plain).Rows([1], (row, item) => row.Value(" ", item))));
        Assert.Equal("UPDATE `template` AS `t` SET `name_length` = `t`.`id` WHERE `t`.`id` = @p0", GetMySql(new UpdateQuery().Update(t).Set(t.NameLength, t.Id).Where(t.Id.EqualTo(1))));
        Assert.Equal("DELETE FROM `template` AS `t` ORDER BY `t`.`id` DESC LIMIT 5", GetMySql(new DeleteQuery().From(t).OrderBy(t.Id, SortDirection.Descending).Limit(5).WithoutWhere()));
    }

    /// <summary>
    /// Checks that the index hints of the same type can be chained, and each one is written with its own list of indexes.
    /// </summary>
    [Fact]
    public void IndexHintsCanBeChained()
    {
        Assert.Equal("SELECT * FROM `t` FORCE INDEX (`a`) FORCE INDEX (`b`) IGNORE INDEX (`c`)", GetMySql(new SelectQuery().From("t").AddTableHint("t", IndexHint.Force("a").Force("b").Ignore("c"))));
        Assert.Equal("SELECT * FROM `t` IGNORE INDEX (`a`) IGNORE INDEX (`b`)", GetMySql(new SelectQuery().From("t").AddTableHint("t", IndexHint.Ignore("a").Ignore("b"))));
    }

    /// <summary>
    /// Checks that a value is written as an SQL literal by its type, and one that has no literal form is refused; the dialect has a limit of parameters and has no function for the generated key.
    /// </summary>
    [Fact]
    public void ValuesAreWrittenAsLiteralsByTheirType()
    {
        AnsiSqlDialect dialect = AnsiSqlDialect.Instance;
        Assert.Equal("NULL", dialect.WrapValue(null));
        Assert.Equal("NULL", dialect.WrapValue(DBNull.Value));
        Assert.Equal("TRUE", dialect.WrapValue(true));
        Assert.Equal("FALSE", dialect.WrapValue(false));
        Assert.Equal("'it''s'", dialect.WrapValue("it's"));
        Assert.Equal("'x'", dialect.WrapValue('x'));
        Assert.Equal("'6f9619ff-8b86-d011-b42d-00c04fc964ff'", dialect.WrapValue(Guid.Parse("6f9619ff-8b86-d011-b42d-00c04fc964ff")));
        Assert.Equal("'2026-01-02 03:04:05'", dialect.WrapValue(new DateTime(2026, 1, 2, 3, 4, 5)));
        Assert.Equal("'2026-01-02 03:04:05+01:00'", dialect.WrapValue(new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.FromHours(1))));
        Assert.Equal("'2026-01-02'", dialect.WrapValue(new DateOnly(2026, 1, 2)));
        Assert.Equal("'03:04:05'", dialect.WrapValue(new TimeOnly(3, 4, 5)));
        Assert.Equal("1", dialect.WrapValue(SortDirection.Descending));
        Assert.Equal("1.5", dialect.WrapValue(1.5m));
        Assert.Throws<NotSupportedException>(() => dialect.WrapValue(new byte[] { 1 }));
        Assert.Equal(2000, dialect.MaxParameterCount);
        Assert.Throws<NotSupportedException>(() => dialect.GetLastInsertId());
        Assert.Throws<ArgumentOutOfRangeException>(() => GetAnsiSql(new SelectQuery().From("a").Join((JoinType)99, ("b", null), new PredicateCollection())));
    }
}
