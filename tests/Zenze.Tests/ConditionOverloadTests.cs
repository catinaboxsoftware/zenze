using System.Linq;
using Xunit;
using Zenze.Queries.Mapping;
using Zenze.Queries.Predicates;
using Zenze.Queries.Statements;
using Zenze.TestFixtures;
using static Zenze.Queries.Expressions.SqlExpression;
using static Zenze.Tests.Support.Sql;

namespace Zenze.Tests;

/// <summary>
/// Protects the conditions written on columns and expressions (EqualTo, GreaterThan, In, Like, Between, IsNull and the others): each comparison accepts a value,
/// a column, an expression without a type and a query, and a column that accepts NULL is compared with a column that does not, and the reverse.
/// </summary>
public sealed class ConditionOverloadTests
{
    /// <summary>
    /// Gets the text of the conditions as the WHERE clause of a query
    /// </summary>
    private static string GetWhereSql(PredicateCollection where) => GetMySql(new SelectQuery().From("t").Where(where))["SELECT * FROM `t` WHERE ".Length..];

    /// <summary>
    /// Checks that every comparison of a typed column accepts a value, another column, an expression without a type and a query, and writes its own operator.
    /// </summary>
    [Fact]
    public void ComparisonsOfATypedColumnAcceptValuesColumnsExpressionsAndQueries()
    {
        FixtureTableMap t = new("t");
        SelectQuery ids = new SelectQuery().Select("id").From("b");
        (string op, PredicateCollection[] forms)[] cases =
        [
            ("=", [t.Id.EqualTo(1), t.Id.EqualTo(t.NameLength), t.Id.EqualTo(Lower("x")), t.Id.EqualTo(ids)]),
            ("<>", [t.Id.NotEqualTo(1), t.Id.NotEqualTo(t.NameLength), t.Id.NotEqualTo(Lower("x")), t.Id.NotEqualTo(ids)]),
            (">", [t.Id.GreaterThan(1), t.Id.GreaterThan(t.NameLength), t.Id.GreaterThan(Lower("x")), t.Id.GreaterThan(ids)]),
            (">=", [t.Id.GreaterThanOrEqualTo(1), t.Id.GreaterThanOrEqualTo(t.NameLength), t.Id.GreaterThanOrEqualTo(Lower("x")), t.Id.GreaterThanOrEqualTo(ids)]),
            ("<", [t.Id.LessThan(1), t.Id.LessThan(t.NameLength), t.Id.LessThan(Lower("x")), t.Id.LessThan(ids)]),
            ("<=", [t.Id.LessThanOrEqualTo(1), t.Id.LessThanOrEqualTo(t.NameLength), t.Id.LessThanOrEqualTo(Lower("x")), t.Id.LessThanOrEqualTo(ids)])
        ];
        foreach ((string op, PredicateCollection[] forms) in cases)
        {
            string[] expected = [$"`t`.`id` {op} @p0", $"`t`.`id` {op} `t`.`name_length`", $"`t`.`id` {op} LOWER(`x`)", $"`t`.`id` {op} (SELECT `id` FROM `b`)"];
            Assert.Equal(expected, forms.Select(GetWhereSql));
        }
    }

    /// <summary>
    /// Checks that a column without a type accepts any value, and the conditions on a column of the generated maps cover lists, patterns and ranges, with their negations.
    /// </summary>
    [Fact]
    public void ConditionsOfUntypedAndTypedColumnsWriteTheirOperators()
    {
        FixtureTableMap t = new("t");
        SelectQuery ids = new SelectQuery().Select("id").From("b");
        Assert.Equal("LOWER(`a`) <> @p0", GetWhereSql(Lower("a").NotEqualTo(1)));
        Assert.Equal("LOWER(`a`) >= @p0", GetWhereSql(Lower("a").GreaterThanOrEqualTo(1)));
        Assert.Equal("LOWER(`a`) < @p0", GetWhereSql(Lower("a").LessThan(1)));
        Assert.Equal("LOWER(`a`) NOT LIKE @p0", GetWhereSql(Lower("a").NotLike("x%")));
        Assert.Equal("LOWER(`a`) NOT BETWEEN @p0 AND @p1", GetWhereSql(Lower("a").NotBetween(1, 2)));
        Assert.Equal("`t`.`id` NOT IN (@p0, @p1)", GetWhereSql(t.Id.NotIn([1, 2])));
        Assert.Equal("`t`.`id` NOT IN (SELECT `id` FROM `b`)", GetWhereSql(t.Id.NotIn(ids)));
        Assert.Equal("`t`.`name` LIKE @p0", GetWhereSql(t.Name.Like("a%")));
        Assert.Equal("`t`.`name` NOT LIKE @p0 ESCAPE '!'", GetWhereSql(t.Name.NotLike("a!%", '!')));
        Assert.Equal("`t`.`id` BETWEEN @p0 AND @p1", GetWhereSql(t.Id.Between(1, 2)));
        Assert.Equal("`t`.`id` NOT BETWEEN @p0 AND @p1", GetWhereSql(t.Id.NotBetween(1, 2)));
        Assert.Equal("LOWER(`a`) IS NOT NULL", GetWhereSql(Lower("a").IsNotNull()));
    }

    /// <summary>
    /// Checks that a column that accepts NULL is compared with a column of the same type that does not, and the reverse, and it has its own IN lists.
    /// </summary>
    [Fact]
    public void NullableColumnsAreComparedWithColumnsThatAreNot()
    {
        FixtureTableMap t = new("t");
        ColumnMap<int?> age = new(t, "age");
        (string op, PredicateCollection nullableFirst, PredicateCollection nullableSecond)[] cases =
        [
            ("=", age.EqualTo(t.Id), t.Id.EqualTo(age)),
            ("<>", age.NotEqualTo(t.Id), t.Id.NotEqualTo(age)),
            (">", age.GreaterThan(t.Id), t.Id.GreaterThan(age)),
            (">=", age.GreaterThanOrEqualTo(t.Id), t.Id.GreaterThanOrEqualTo(age)),
            ("<", age.LessThan(t.Id), t.Id.LessThan(age)),
            ("<=", age.LessThanOrEqualTo(t.Id), t.Id.LessThanOrEqualTo(age))
        ];
        foreach ((string op, PredicateCollection nullableFirst, PredicateCollection nullableSecond) in cases)
        {
            Assert.Equal($"`t`.`age` {op} `t`.`id`", GetWhereSql(nullableFirst));
            Assert.Equal($"`t`.`id` {op} `t`.`age`", GetWhereSql(nullableSecond));
        }

        Assert.Equal("`t`.`age` IN (@p0, @p1)", GetWhereSql(age.In([1, 2])));
        Assert.Equal("`t`.`age` NOT IN (@p0)", GetWhereSql(age.NotIn([3])));
    }
}
