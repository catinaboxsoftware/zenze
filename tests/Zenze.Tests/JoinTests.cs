using System;
using Xunit;
using Zenze.Providers.MySql.Indexes;
using Zenze.Queries.Clauses;
using Zenze.Queries.Expressions;
using Zenze.Queries.Mapping;
using Zenze.Queries.Modifiers;
using Zenze.Queries.Predicates;
using Zenze.Queries.Statements;
using Zenze.Tests.Support;
using static Zenze.Queries.Expressions.SqlExpression;
using static Zenze.Tests.Support.Sql;

namespace Zenze.Tests;

/// <summary>
/// Protects the SQL written for joins, cross joins and index hints.
/// </summary>
public sealed class JoinTests
{
    /// <summary>
    /// Checks that join on columns qualifies the joined column.
    /// </summary>
    [Fact]
    public void JoinOnColumnsQualifiesTheJoinedColumn() => Assert.Equal("SELECT * FROM `users` AS `u` INNER JOIN `orders` AS `o` ON `o`.`user_id` = `u`.`id`", GetMySql(new SelectQuery().From("users", "u").InnerJoin(("orders", "o"), "user_id", "u.id")));

    /// <summary>
    /// Checks that join types.
    /// </summary>
    [Fact]
    public void JoinTypes()
    {
        var query = new SelectQuery().From("a")
            .LeftJoin(("b", null), "a_id", "a.id")
            .RightJoin(("c", null), "a_id", "a.id")
            .FullJoin(("d", null), "a_id", "a.id");
        Assert.Equal("SELECT * FROM \"a\" LEFT JOIN \"b\" ON \"b\".\"a_id\" = \"a\".\"id\" RIGHT JOIN \"c\" ON \"c\".\"a_id\" = \"a\".\"id\" FULL JOIN \"d\" ON \"d\".\"a_id\" = \"a\".\"id\"", GetAnsiSql(query));
        Assert.Throws<NotSupportedException>(() => GetMySql(query));
    }

    /// <summary>
    /// Checks that join with mapped tables and columns.
    /// </summary>
    [Fact]
    public void JoinWithMappedTablesAndColumns()
    {
        var users = new TestTableMap("users", "u", "id");
        var orders = new TestTableMap("orders", "o", "user_id");
        Assert.Equal("SELECT * FROM `users` AS `u` LEFT JOIN `orders` AS `o` ON `o`.`user_id` = `u`.`id`",
            GetMySql(new SelectQuery().From(users).LeftJoin(orders, orders["user_id"], users["id"])));
    }

    /// <summary>
    /// Checks that join on expressions and predicate collections.
    /// </summary>
    [Fact]
    public void JoinOnExpressionsAndPredicateCollections()
    {
        var condition = new PredicateCollection().AddRelation("p.user_id", "u.id").AddComparison("p.active", true);
        Assert.Equal("SELECT * FROM `users` AS `u` INNER JOIN `profiles` AS `p` ON `p`.`user_id` = `u`.`id` AND `p`.`active` = @p0 LEFT JOIN `emails` AS `e` ON LOWER(`e`.`address`) = `u`.`email`",
            GetMySql(new SelectQuery().From("users", "u")
                .InnerJoin(("profiles", "p"), condition)
                .LeftJoin(("emails", "e"), Lower(Column("e.address")), Column("u.email"))));
    }

    /// <summary>
    /// Checks that join with a subquery.
    /// </summary>
    [Fact]
    public void JoinWithASubquery()
    {
        var totalsQuery = new SelectQuery().Select("user_id").Select(Sum("total").As("tot")).From("orders").GroupBy("user_id");
        Assert.Equal("SELECT * FROM `users` AS `u` INNER JOIN (SELECT `user_id`, SUM(`total`) AS `tot` FROM `orders` GROUP BY `user_id`) AS `t` ON `t`.`user_id` = `u`.`id`",
            GetMySql(new SelectQuery().From("users", "u").InnerJoin((totalsQuery, "t"), "user_id", "u.id")));
    }

    /// <summary>
    /// Checks that cross join has no condition.
    /// </summary>
    [Fact]
    public void CrossJoinHasNoCondition()
    {
        Assert.Equal("SELECT * FROM `calendar` AS `d` CROSS JOIN `shops` AS `s`",
            GetMySql(new SelectQuery().From("calendar", "d").CrossJoin(("shops", "s"))));
        Assert.Throws<ArgumentException>(() => new SelectQuery().From("a").Join(JoinType.Cross, ("b", null), "x", "a.x"));
    }

    /// <summary>
    /// Checks that extra from tables become cross joins when there are joins.
    /// </summary>
    [Fact]
    public void ExtraFromTablesBecomeCrossJoinsWhenThereAreJoins()
    {
        Assert.Equal("SELECT * FROM `u`, `x`", GetMySql(new SelectQuery().From("u").From("x")));
        Assert.Equal("SELECT * FROM `users` AS `u` CROSS JOIN `x` INNER JOIN `orders` AS `o` ON `o`.`user_id` = `u`.`id`",
            GetMySql(new SelectQuery().From("users", "u").From("x").InnerJoin(("orders", "o"), "user_id", "u.id")));
    }

    /// <summary>
    /// Checks that join without from throws.
    /// </summary>
    [Fact]
    public void JoinWithoutFromThrows() => Assert.Throws<InvalidOperationException>(() => GetMySql(new SelectQuery().InnerJoin(("orders", "o"), "user_id", "u.id")));

    /// <summary>
    /// Checks that index hints on from and join tables.
    /// </summary>
    [Fact]
    public void IndexHintsOnFromAndJoinTables()
    {
        var query = new SelectQuery()
            .From("orders", "o")
            .InnerJoin(("users", "u"), "id", "o.user_id")
            .AddTableHint("o", IndexHint.Use("idx_user").ForJoin().Use("idx_date").ForOrderBy().Ignore("idx_total"))
            .AddTableHint("u", IndexHint.Force("PRIMARY").Ignore("idx_email").ForGroupBy());
        Assert.Equal("SELECT * FROM `orders` AS `o` USE INDEX FOR JOIN (`idx_user`) USE INDEX FOR ORDER BY (`idx_date`) IGNORE INDEX (`idx_total`) INNER JOIN `users` AS `u` FORCE INDEX (`PRIMARY`) IGNORE INDEX FOR GROUP BY (`idx_email`) ON `u`.`id` = `o`.`user_id`",
            GetMySql(query));
    }

    /// <summary>
    /// Checks that a hint is added to a table by its alias, its name or its map, in the FROM clause or in a join, and a missing, ambiguous or null table or hint is refused.
    /// </summary>
    [Fact]
    public void TableHintsFindTheTableInTheQuery()
    {
        TestTableMap users = new("users", "u", "id");
        TestTableMap orders = new("orders", null, "user_id");
        SelectQuery selectQuery = new SelectQuery().From(users).InnerJoin(orders, "user_id", "u.id")
            .AddTableHint(users, IndexHint.Use("a"))
            .AddTableHint("orders", IndexHint.Force("b"));
        Assert.Equal("SELECT * FROM `users` AS `u` USE INDEX (`a`) INNER JOIN `orders` FORCE INDEX (`b`) ON `orders`.`user_id` = `u`.`id`", GetMySql(selectQuery));
        Assert.Throws<NotSupportedException>(() => GetAnsiSql(new SelectQuery().From("t").AddTableHint("t", IndexHint.Use("a"))));
        Assert.Throws<InvalidOperationException>(() => new SelectQuery().From("t").AddTableHint("x", IndexHint.Use("a")));
        Assert.Throws<InvalidOperationException>(() => new SelectQuery().From("t", "x").InnerJoin(("u", "x"), "id", "x.id").AddTableHint("x", IndexHint.Use("a")));
        Assert.Throws<InvalidOperationException>(() => new SelectQuery().From("t").AddTableHint(users, IndexHint.Use("a")));
        Assert.Throws<ArgumentException>(() => new SelectQuery().From("t").AddTableHint(" ", IndexHint.Use("a")));
        ITableHint? noHint = null;
        TableMapBase? noTable = null;
#pragma warning disable CS8604
        Assert.Throws<ArgumentNullException>(() => new SelectQuery().From("t").AddTableHint("t", noHint));
        Assert.Throws<ArgumentNullException>(() => new SelectQuery().From(users).AddTableHint(users, noHint));
        Assert.Throws<ArgumentNullException>(() => new SelectQuery().From(users).AddTableHint(noTable, IndexHint.Use("a")));
#pragma warning restore CS8604
    }

    /// <summary>
    /// Checks that index hints are immutable and validated.
    /// </summary>
    [Fact]
    public void IndexHintsAreImmutableAndValidated()
    {
        var hint = IndexHint.Use("a");
        var scoped = hint.ForJoin().Ignore("b");
        Assert.Single(hint.Clauses);
        Assert.Equal(IndexHintScope.All, hint.Clauses[0].Scope);
        Assert.Equal(2, scoped.Clauses.Count);
        Assert.Throws<ArgumentException>(() => IndexHint.Use());
        Assert.Throws<ArgumentException>(() => IndexHint.Force(" "));
    }
}
