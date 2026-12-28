using System;
using Xunit;
using Zenze.Queries.Mapping;
using Zenze.Queries.Predicates;
using Zenze.Queries.Statements;
using Zenze.TestFixtures;
using static Zenze.Queries.Expressions.SqlExpression;
using static Zenze.Tests.Support.Sql;

namespace Zenze.Tests;

/// <summary>
/// Protects the overloads of the predicate collection that link a condition with AND or with OR, on column names, untyped expressions and typed columns:
/// each one writes the same condition, linked by its own operator.
/// </summary>
public sealed class PredicateOverloadTests
{
    /// <summary>
    /// Builds a WHERE clause on a test query, after a first condition that carries no operator, and returns its text
    /// </summary>
    private static string GetWhereSql(Action<PredicateCollection> build)
    {
        SelectQuery query = new SelectQuery().From("t");
        PredicateCollection where = query.GetWhere().AddIsNull("z");
        build(where);
        return GetMySql(query)["SELECT * FROM `t` WHERE `z` IS NULL ".Length..];
    }

    /// <summary>
    /// Checks that a comparison on a column name, on an untyped expression and on a typed column is linked with AND or with OR, also against lists, queries, columns and expressions.
    /// </summary>
    [Fact]
    public void ComparisonsAreLinkedWithAndOrOr()
    {
        FixtureTableMap t = new("t");
        SelectQuery ids = new SelectQuery().Select("id").From("b");
        Assert.Equal("AND a = 1 AND `a` = @p0 AND LOWER(`b`) = @p1 OR LOWER(`c`) = @p2", GetWhereSql(w => w.AddRawAnd("a = 1").AddComparisonAnd("a", 1).AddComparisonAnd(Lower("b"), 2).AddComparisonOr(Lower("c"), 3)));
        Assert.Equal("AND `t`.`id` = @p0 OR `t`.`id` = @p1", GetWhereSql(w => w.AddComparisonAnd(t.Id, 5).AddComparisonOr(t.Id, 6)));
        Assert.Equal("AND `t`.`id` IN (@p0, @p1) OR `t`.`id` NOT IN (@p2)", GetWhereSql(w => w.AddComparisonAnd(t.Id, new[] { 1, 2 }, Operator.In).AddComparisonOr(t.Id, new[] { 3 }, Operator.NotIn)));
        Assert.Equal("AND `t`.`id` IN (SELECT `id` FROM `b`) OR `t`.`id` NOT IN (SELECT `id` FROM `b`)", GetWhereSql(w => w.AddComparisonAnd(t.Id, ids, Operator.In).AddComparisonOr(t.Id, ids, Operator.NotIn)));
        Assert.Equal("AND `t`.`id` = `t`.`name_length` OR `t`.`id` > `t`.`name_length`", GetWhereSql(w => w.AddComparisonAnd(t.Id, t.NameLength).AddComparisonOr(t.Id, t.NameLength, Operator.GreaterThan)));
        Assert.Equal("AND `t`.`created_at` < CURRENT_TIMESTAMP OR `t`.`created_at` > CURRENT_TIMESTAMP", GetWhereSql(w => w.AddComparisonAnd(t.CreatedAt, CurrentTimestamp(), Operator.LessThan).AddComparisonOr(t.CreatedAt, CurrentTimestamp(), Operator.GreaterThan)));
        ColumnMap<int?> age = new(t, "age");
        Assert.Equal("AND `t`.`age` IN (@p0, @p1) OR `t`.`age` NOT IN (@p2)", GetWhereSql(w => w.AddComparisonAnd(age, new[] { 1, 2 }, Operator.In).AddComparisonOr(age, new[] { 3 }, Operator.NotIn)));
    }

    /// <summary>
    /// Checks that LIKE and NOT LIKE on a column name, on an untyped expression and on a typed column, with or without escape, are linked with AND or with OR.
    /// </summary>
    [Fact]
    public void LikesAreLinkedWithAndOrOr()
    {
        FixtureTableMap t = new("t");
        Assert.Equal("AND `a` LIKE @p0 OR `b` LIKE @p1 ESCAPE '!' AND `c` NOT LIKE @p2 OR `d` NOT LIKE @p3", GetWhereSql(w => w.AddLikeAnd("a", "x%").AddLikeOr("b", "y%", '!').AddNotLikeAnd("c", "z%").AddNotLikeOr("d", "w%")));
        Assert.Equal("AND LOWER(`a`) LIKE @p0 OR LOWER(`b`) LIKE @p1 AND LOWER(`c`) NOT LIKE @p2 OR LOWER(`d`) NOT LIKE @p3 AND LOWER(`e`) NOT LIKE @p4", GetWhereSql(w => w.AddLikeAnd(Lower("a"), "x%").AddLikeOr(Lower("b"), "y%").AddNotLikeAnd(Lower("c"), "z%").AddNotLikeOr(Lower("d"), "w%").AddNotLike(Lower("e"), "v%")));
        Assert.Equal("AND `t`.`name` LIKE @p0 AND `t`.`name` LIKE @p1 OR `t`.`name` LIKE @p2 AND `t`.`name` NOT LIKE @p3 AND `t`.`name` NOT LIKE @p4 OR `t`.`name` NOT LIKE @p5",
            GetWhereSql(w => w.AddLike(t.Name, "a%").AddLikeAnd(t.Name, "b%").AddLikeOr(t.Name, "c%").AddNotLike(t.Name, "d%").AddNotLikeAnd(t.Name, "e%").AddNotLikeOr(t.Name, "f%")));
    }

    /// <summary>
    /// Checks that BETWEEN and NOT BETWEEN on a column name, on an untyped expression and on a typed column are linked with AND or with OR.
    /// </summary>
    [Fact]
    public void BetweensAreLinkedWithAndOrOr()
    {
        FixtureTableMap t = new("t");
        Assert.Equal("AND `a` BETWEEN @p0 AND @p1 OR `b` BETWEEN @p2 AND @p3 AND `c` NOT BETWEEN @p4 AND @p5 OR `d` NOT BETWEEN @p6 AND @p7 AND `e` NOT BETWEEN @p8 AND @p9 OR `f` NOT BETWEEN @p10 AND @p11",
            GetWhereSql(w => w.AddBetweenAnd("a", 1, 2).AddBetweenOr("b", 3, 4).AddNotBetweenAnd("c", 5, 6).AddNotBetweenOr("d", 7, 8).AddNotBetween("e", 9, 10).AddNotBetweenOr("f", 11, 12)));
        Assert.Equal("AND ABS(`a`) BETWEEN @p0 AND @p1 OR ABS(`b`) BETWEEN @p2 AND @p3 AND ABS(`c`) NOT BETWEEN @p4 AND @p5 OR ABS(`d`) NOT BETWEEN @p6 AND @p7",
            GetWhereSql(w => w.AddBetweenAnd(Abs("a"), 1, 2).AddBetweenOr(Abs("b"), 3, 4).AddNotBetweenAnd(Abs("c"), 5, 6).AddNotBetweenOr(Abs("d"), 7, 8)));
        Assert.Equal("AND `t`.`id` BETWEEN @p0 AND @p1 OR `t`.`id` BETWEEN @p2 AND @p3 AND `t`.`id` NOT BETWEEN @p4 AND @p5 AND `t`.`id` NOT BETWEEN @p6 AND @p7 OR `t`.`id` NOT BETWEEN @p8 AND @p9",
            GetWhereSql(w => w.AddBetweenAnd(t.Id, 1, 2).AddBetweenOr(t.Id, 3, 4).AddNotBetween(t.Id, 5, 6).AddNotBetweenAnd(t.Id, 7, 8).AddNotBetweenOr(t.Id, 9, 10)));
    }

    /// <summary>
    /// Checks that a nested collection, a raw condition and a relation between columns are linked with AND or with OR, with the four forms of columns and expressions.
    /// </summary>
    [Fact]
    public void NestedRawAndRelationConditionsAreLinkedWithAndOrOr()
    {
        Assert.Equal("AND (`a` = @p0 OR `b` = @p1) OR (`c` = @p2 AND `d` = @p3) AND x = 1 OR y = 2",
            GetWhereSql(w => w.AddNestedAnd(new PredicateCollection().AddComparison("a", 1).AddComparisonOr("b", 2)).AddNestedOr(new PredicateCollection().AddComparison("c", 3).AddComparison("d", 4)).AddRawAnd("x = 1").AddRawOr("y = 2")));
        Assert.Equal("AND `a` = `b` AND `c` = LOWER(`d`) AND LOWER(`e`) = `f` AND LOWER(`g`) = LOWER(`h`) OR `i` = `j` OR `k` = LOWER(`l`) OR LOWER(`m`) = `n` OR LOWER(`o`) = LOWER(`p`)",
            GetWhereSql(w => w.AddRelationAnd("a", "b").AddRelationAnd("c", Lower("d")).AddRelationAnd(Lower("e"), "f").AddRelationAnd(Lower("g"), Lower("h")).AddRelationOr("i", "j").AddRelationOr("k", Lower("l")).AddRelationOr(Lower("m"), "n").AddRelationOr(Lower("o"), Lower("p"))));
    }

    /// <summary>
    /// Checks that IS NULL, IS NOT NULL and the existence of a subquery are linked with AND or with OR, on a column name and on an expression.
    /// </summary>
    [Fact]
    public void NullAndExistsConditionsAreLinkedWithAndOrOr()
    {
        SelectQuery sub = new SelectQuery().SelectRaw("1").From("b");
        Assert.Equal("AND `a` IS NULL OR `b` IS NULL AND `c` IS NOT NULL AND LOWER(`d`) IS NULL OR LOWER(`e`) IS NULL AND LOWER(`f`) IS NOT NULL AND LOWER(`g`) IS NOT NULL OR LOWER(`h`) IS NOT NULL",
            GetWhereSql(w => w.AddIsNullAnd("a").AddIsNullOr("b").AddIsNotNullAnd("c").AddIsNullAnd(Lower("d")).AddIsNullOr(Lower("e")).AddIsNotNull(Lower("f")).AddIsNotNullAnd(Lower("g")).AddIsNotNullOr(Lower("h"))));
        Assert.Equal("AND EXISTS (SELECT 1 FROM `b`) OR EXISTS (SELECT 1 FROM `b`) AND NOT EXISTS (SELECT 1 FROM `b`) OR NOT EXISTS (SELECT 1 FROM `b`)",
            GetWhereSql(w => w.AddExistsAnd(sub).AddExistsOr(sub).AddNotExistsAnd(sub).AddNotExistsOr(sub)));
    }
}
