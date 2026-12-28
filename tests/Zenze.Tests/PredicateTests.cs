using System;
using System.Collections.Generic;
using Xunit;
using Zenze.Queries.Expressions;
using Zenze.Queries.Predicates;
using Zenze.Queries.Statements;
using Zenze.Tests.Support;
using static Zenze.Queries.Expressions.SqlExpression;
using static Zenze.Tests.Support.Sql;

namespace Zenze.Tests;

/// <summary>
/// Protects the SQL written for WHERE predicates: comparisons, IN lists, NULL checks, BETWEEN, relations and nesting.
/// </summary>
public sealed class PredicateTests
{
    /// <summary>
    /// Builds a WHERE clause on a test query and returns its text
    /// </summary>
    private static string GetWhereSql(Action<PredicateCollection> build)
    {
        var query = new SelectQuery().From("t");
        build(query.GetWhere());
        return GetMySql(query)["SELECT * FROM `t` WHERE ".Length..];
    }

    /// <summary>
    /// Checks that comparisons are parametrized with and or.
    /// </summary>
    [Fact]
    public void ComparisonsAreParametrizedWithAndOr() => Assert.Equal("`a` = @p0 AND `b` > @p1 OR `c` LIKE @p2", GetWhereSql(w => w.AddComparison("a", 1).AddComparison("b", 2, Operator.GreaterThan).AddComparisonOr("c", "x%", Operator.Like)));

    /// <summary>
    /// Checks that operator passed as value is rejected.
    /// </summary>
    [Fact]
    public void OperatorPassedAsValueIsRejected() => Assert.Throws<ArgumentException>(() => new PredicateCollection().AddComparison("a", Operator.IsNull));

    /// <summary>
    /// Checks that in expands lists and handles empty lists.
    /// </summary>
    [Fact]
    public void InExpandsListsAndHandlesEmptyLists()
    {
        Assert.Equal("`a` IN (@p0, @p1, @p2)", GetWhereSql(w => w.AddComparison("a", new[] { 1, 2, 3 }, Operator.In)));
        Assert.Equal("`a` IN (@p0)", GetWhereSql(w => w.AddComparison("a", 5, Operator.In)));
        Assert.Equal("`a` IN (@p0)", GetWhereSql(w => w.AddComparison("a", "abc", Operator.In)));
        Assert.Equal("1 = 0", GetWhereSql(w => w.AddComparison("a", Array.Empty<int>(), Operator.In)));
        Assert.Equal("1 = 1", GetWhereSql(w => w.AddComparison("a", new List<int>(), Operator.NotIn)));
    }

    /// <summary>
    /// Checks that in with a subquery.
    /// </summary>
    [Fact]
    public void InWithASubquery() => Assert.Equal("`a` IN (SELECT `id` FROM `b`)", GetWhereSql(w => w.AddComparison("a", new SelectQuery().Select("id").From("b"), Operator.In)));

    /// <summary>
    /// Checks that null checks on columns and expressions.
    /// </summary>
    [Fact]
    public void NullChecksOnColumnsAndExpressions() => Assert.Equal("`a` IS NULL AND NULLIF(`b`, @p0) IS NULL OR `c` IS NOT NULL", GetWhereSql(w => w.AddIsNull("a").AddIsNull(NullIf("b", "")).AddIsNotNullOr("c")));

    /// <summary>
    /// Checks that between with values and expressions.
    /// </summary>
    [Fact]
    public void BetweenWithValuesAndExpressions() => Assert.Equal("`a` BETWEEN @p0 AND @p1 AND DATE(`b`) NOT BETWEEN @p2 AND CURRENT_DATE AND `c` BETWEEN `d` AND CURRENT_TIMESTAMP", GetWhereSql(w => w.AddBetween("a", 1, 10).AddNotBetween(Func("DATE", "b"), new DateOnly(2026, 1, 1), CurrentDate()).AddBetween("c", Column("d"), CurrentTimestamp())));

    /// <summary>
    /// Checks that relations between columns maps and expressions.
    /// </summary>
    [Fact]
    public void RelationsBetweenColumnsMapsAndExpressions()
    {
        var users = new TestTableMap("users", "u", "id", "email");
        Assert.Equal("`o`.`user_id` = `u`.`id` AND LOWER(`u`.`email`) = `p`.`email` AND `a` <> `b`",
            GetWhereSql(w => w.AddRelation("o.user_id", users["id"]).AddRelation(Lower(users["email"]), "p.email").AddRelation("a", "b", Operator.NotEquals)));
    }

    /// <summary>
    /// Checks that expressions and column maps as values are not parametrized.
    /// </summary>
    [Fact]
    public void ExpressionsAndColumnMapsAsValuesAreNotParametrized()
    {
        var orders = new TestTableMap("orders", "o", "total");
        Assert.Equal("`o`.`total` > AVG(`o`.`total`) AND `x` = `o`.`total`",
            GetWhereSql(w => w.AddComparison(orders["total"], Avg(orders["total"]), Operator.GreaterThan).AddComparison("x", orders["total"])));
    }

    /// <summary>
    /// Checks that exists nested and raw.
    /// </summary>
    [Fact]
    public void ExistsNestedAndRaw()
    {
        var subQuery = new SelectQuery().SelectRaw("1").From("o");
        var nested = new PredicateCollection().AddComparison("b", 1).AddComparisonOr("c", 2);
        Assert.Equal("EXISTS (SELECT 1 FROM `o`) AND NOT EXISTS (SELECT 1 FROM `o`) AND (`b` = @p0 OR `c` = @p1) AND x > 0",
            GetWhereSql(w => w.AddExists(subQuery).AddNotExists(subQuery).AddNested(nested).AddRaw("x > 0")));
    }

    /// <summary>
    /// Checks that value to value comparison.
    /// </summary>
    [Fact]
    public void ValueToValueComparison() => Assert.Equal("@p0 = @p1", GetWhereSql(w => w.AddComparison(Value(1), 2)));

    /// <summary>
    /// Checks that LIKE and NOT LIKE write the escape character as a literal of the dialect (MySQL doubles the backslash), and LikePattern escapes the wildcards of a searched text.
    /// </summary>
    [Fact]
    public void LikeWritesTheEscapeCharacter()
    {
        TestTableMap users = new("users", "u", "name");
        PredicateCollection where = new PredicateCollection().AddLike(users["name"], "%50\\%%", '\\').AddNotLikeOr("u.code", "x!_%", '!').AddLike("u.city", "Ro%");
        SelectQuery query = new SelectQuery().Select("u.name").From("users", "u").Where(where);
        Assert.Equal("SELECT `u`.`name` FROM `users` AS `u` WHERE `u`.`name` LIKE @p0 ESCAPE '\\\\' OR `u`.`code` NOT LIKE @p1 ESCAPE '!' AND `u`.`city` LIKE @p2", GetMySql(query));
        Assert.Equal("SELECT \"u\".\"name\" FROM \"users\" AS \"u\" WHERE \"u\".\"name\" LIKE @p0 ESCAPE '\\' OR \"u\".\"code\" NOT LIKE @p1 ESCAPE '!' AND \"u\".\"city\" LIKE @p2", GetAnsiSql(query));

        Assert.Equal("50\\%\\_\\\\x", LikePattern.Escape("50%_\\x", '\\'));
        Assert.Equal("a!%!_![b]!!", LikePattern.Escape("a%_[b]!", '!'));
        Assert.Throws<ArgumentException>(() => LikePattern.Escape("a", '['));
        Assert.Throws<ArgumentException>(() => LikePattern.Escape("a", '%'));
    }

    /// <summary>
    /// Checks that the conditions created from a column are named after the SQL operators, and a parent collection joins them: a side joined by the other operator keeps its parentheses,
    /// and a collection with more conditions added to a parent is written in parentheses.
    /// </summary>
    [Fact]
    public void CreatesConditionsFromAColumn()
    {
        TestTableMap orders = new("orders", "o", "id", "status", "total", "code", "deleted_at", "created_at");
        PredicateCollection where = new PredicateCollection().Add(orders["status"].EqualTo("paid").AddOr(orders["total"].GreaterThan(100))).AddAnd(orders["id"].In(new object[] { 1, 2 }));
        Assert.Equal("SELECT `o`.`id` FROM `orders` AS `o` WHERE (`o`.`status` = @p0 OR `o`.`total` > @p1) AND `o`.`id` IN (@p2, @p3)", GetMySql(new SelectQuery().Select(orders["id"]).From(orders).Where(where)));

        Assert.Equal("SELECT `o`.`total` AS `b` FROM `orders` AS `o`", GetMySql(new SelectQuery().Select(orders["total"].As("a").As("b")).From(orders)));

        PredicateCollection others = orders["code"].Like("X!%%", '!').AddAnd(orders["deleted_at"].IsNull()).AddAnd(orders["created_at"].Between(1, 2)).AddAnd(orders["status"].NotIn(new[] { "a" })).AddAnd(orders["total"].LessThanOrEqualTo(5));
        Assert.Equal("SELECT `o`.`id` FROM `orders` AS `o` WHERE `o`.`code` LIKE @p0 ESCAPE '!' AND `o`.`deleted_at` IS NULL AND `o`.`created_at` BETWEEN @p1 AND @p2 AND `o`.`status` NOT IN (@p3) AND `o`.`total` <= @p4", GetMySql(new SelectQuery().Select(orders["id"]).From(orders).Where(others)));
    }

    /// <summary>
    /// Checks that a collection with more conditions added with Add goes in parentheses, so AND and OR keep their meaning; a single condition is added as it is.
    /// </summary>
    [Fact]
    public void AddParenthesizesACollectionWithMoreConditions()
    {
        PredicateCollection paidOrBig = Column("s").EqualTo("paid").AddOr(Column("t").GreaterThan(100));
        Assert.Equal("(`s` = @p0 OR `t` > @p1) AND `c` = @p2", GetWhereSql(w => w.Add(paidOrBig).Add(Column("c").EqualTo("IT"))));
        Assert.Equal("`c` = @p0 OR `s` = @p1", GetWhereSql(w => w.AddComparison("c", "IT").AddOr(Column("s").EqualTo("paid"))));

        //le parentesi si decidono quando la query viene costruita, quindi valgono anche per le condizioni aggiunte dopo e nelle copie
        PredicateCollection later = Column("x").EqualTo(5);
        SelectQuery query = new SelectQuery().From("t").Where(w => w.AddComparison("a", 1).Add(later));
        later.AddComparisonOr("y", 2);
        Assert.Equal(GetMySql(query), GetMySql(query.Clone()));
        Assert.EndsWith("`a` = @p0 AND (`x` = @p1 OR `y` = @p2)", GetMySql(query));
    }

    /// <summary>
    /// Checks that a relation between two columns refuses the operators that need a list or have no second operand, and accepts the comparisons and LIKE.
    /// </summary>
    [Fact]
    public void RelationRefusesInAndNullChecks()
    {
        Assert.Throws<ArgumentException>(() => new PredicateCollection().AddRelation("a", "b", Operator.In));
        Assert.Throws<ArgumentException>(() => new PredicateCollection().AddRelation(Column("a"), "b", Operator.NotIn));
        Assert.Throws<ArgumentException>(() => new PredicateCollection().AddRelation("a", Column("b"), Operator.IsNull));
        Assert.Throws<ArgumentException>(() => new PredicateCollection().AddRelation(Column("a"), Column("b"), Operator.IsNotNull));
        Assert.Equal("`a` LIKE `b` AND `a` >= `b`", GetWhereSql(w => w.AddRelation("a", "b", Operator.Like).AddRelation("a", "b", Operator.GreaterThanOrEqual)));
    }
}
