using System;
using Xunit;
using Zenze.Queries.Clauses;
using Zenze.Queries.Expressions;
using Zenze.Queries.Modifiers;
using Zenze.Queries.Predicates;
using Zenze.Queries.Statements;
using Zenze.Tests.Support;
using static Zenze.Tests.Support.Sql;

namespace Zenze.Tests;

/// <summary>
/// Protects the SQL written for the SELECT clauses: columns, sources, ordering, paging, locks, tags and common table expressions.
/// </summary>
public sealed class SelectTests
{
    /// <summary>
    /// Checks that without columns selects all.
    /// </summary>
    [Fact]
    public void WithoutColumnsSelectsAll() => Assert.Equal("SELECT * FROM `users`", GetMySql(new SelectQuery().From("users")));

    /// <summary>
    /// Checks that columns are quoted and aliased.
    /// </summary>
    [Fact]
    public void ColumnsAreQuotedAndAliased() => Assert.Equal("SELECT `u`.`id`, `u`.`email` AS `mail` FROM `users` AS `u`", GetMySql(new SelectQuery().Select(("u.id", null), ("u.email", "mail")).From("users", "u")));

    /// <summary>
    /// Checks that ansi quotes with double quotes.
    /// </summary>
    [Fact]
    public void AnsiQuotesWithDoubleQuotes() => Assert.Equal("SELECT \"u\".\"id\" FROM \"users\" AS \"u\"", GetAnsiSql(new SelectQuery().Select("u.id").From("users", "u")));

    /// <summary>
    /// Checks that distinct is written after select.
    /// </summary>
    [Fact]
    public void DistinctIsWrittenAfterSelect() => Assert.Equal("SELECT DISTINCT `country` FROM `users`", GetMySql(new SelectQuery().Select("country").Distinct().From("users")));

    /// <summary>
    /// Checks that SelectAllColumns qualifies the asterisk with a table alias and with a map.
    /// </summary>
    [Fact]
    public void SelectAllColumnsOfATableAliasAndOfAMap()
    {
        var users = new TestTableMap("users", "u", "id");
        var logs = new TestTableMap("logs", null, "id");
        Assert.Equal("SELECT `o`.*, `u`.*, `logs`.* FROM `users` AS `u`, `logs`",
            GetMySql(new SelectQuery().SelectAllColumns("o").SelectAllColumns(users).SelectAllColumns(logs).From(users).From(logs)));
    }

    /// <summary>
    /// Checks that selectvalues writes parameters and subqueries.
    /// </summary>
    [Fact]
    public void SelectsValuesAndSubqueries()
    {
        var subQuery = new SelectQuery().SelectCount().From("orders");
        var query = new SelectQuery().Select(SqlExpression.Value(42).As("answer"), SqlExpression.Value(subQuery).As("n")).From("users");
        Assert.Equal("SELECT @p0 AS `answer`, (SELECT COUNT(*) FROM `orders`) AS `n` FROM `users`", GetMySql(query));
        Assert.Equal(42, GetMySqlParameters(query)["@p0"]);
    }

    /// <summary>
    /// Checks that raw and count.
    /// </summary>
    [Fact]
    public void RawAndCount() => Assert.Equal("SELECT NOW() AS now, COUNT(*) AS `n` FROM `users`", GetMySql(new SelectQuery().SelectRaw("NOW() AS now").SelectCount("n").From("users")));

    /// <summary>
    /// Checks that order by columns and directions.
    /// </summary>
    [Fact]
    public void OrderByColumnsAndDirections() => Assert.Equal("SELECT * FROM `users` ORDER BY `name` ASC, `id` DESC", GetMySql(new SelectQuery().From("users").OrderBy("name").OrderBy("id", SortDirection.Descending)));

    /// <summary>
    /// Checks that mysql paging.
    /// </summary>
    [Fact]
    public void MySqlPaging()
    {
        Assert.Equal("SELECT * FROM `users` LIMIT 10 OFFSET 20", GetMySql(new SelectQuery().From("users").Limit(10).Offset(20)));
        Assert.Equal("SELECT * FROM `users` LIMIT 10", GetMySql(new SelectQuery().From("users").Limit(10)));
        Assert.Equal("SELECT * FROM `users` LIMIT 18446744073709551615 OFFSET 20", GetMySql(new SelectQuery().From("users").Offset(20)));
    }

    /// <summary>
    /// Checks that ansi paging.
    /// </summary>
    [Fact]
    public void AnsiPaging()
    {
        Assert.Equal("SELECT * FROM \"users\" OFFSET 20 ROWS FETCH NEXT 10 ROWS ONLY", GetAnsiSql(new SelectQuery().From("users").Limit(10).Offset(20)));
        Assert.Equal("SELECT * FROM \"users\" FETCH FIRST 10 ROWS ONLY", GetAnsiSql(new SelectQuery().From("users").Limit(10)));
    }

    /// <summary>
    /// Checks the row locks and their wait options, including the MySQL shared lock syntax.
    /// </summary>
    [Fact]
    public void Locks()
    {
        Assert.Equal("SELECT * FROM `t` FOR UPDATE", GetMySql(new SelectQuery().From("t").ForUpdate()));
        Assert.Equal("SELECT * FROM `t` FOR UPDATE SKIP LOCKED", GetMySql(new SelectQuery().From("t").ForUpdate(LockWait.SkipLocked)));
        Assert.Equal("SELECT * FROM `t` LOCK IN SHARE MODE", GetMySql(new SelectQuery().From("t").ForShare()));
        Assert.Equal("SELECT * FROM `t` FOR SHARE NOWAIT", GetMySql(new SelectQuery().From("t").ForShare(LockWait.NoWait)));
        Assert.Equal("SELECT * FROM \"t\" FOR SHARE", GetAnsiSql(new SelectQuery().From("t").ForShare()));
    }

    /// <summary>
    /// Checks that tags cannot close the comment.
    /// </summary>
    [Fact]
    public void TagsCannotCloseTheComment() => Assert.Equal("/* list */ /* a * /b */ SELECT * FROM `t`", GetMySql(new SelectQuery().AddTag("list").AddTag("a */b").From("t")));

    /// <summary>
    /// Checks that ctes and recursive ctes.
    /// </summary>
    [Fact]
    public void CtesAndRecursiveCtes()
    {
        var recentQuery = new SelectQuery().Select("user_id").From("orders");
        Assert.Equal("WITH `recent` AS (SELECT `user_id` FROM `orders`) SELECT * FROM `recent`",
            GetMySql(new SelectQuery().With("recent", recentQuery).From("recent")));

        var treeQuery = new SelectQuery().Select("id").From("nodes");
        Assert.Equal("WITH RECURSIVE `tree` (`id`) AS (SELECT `id` FROM `nodes`) SELECT * FROM `tree`",
            GetMySql(new SelectQuery().WithRecursive("tree", treeQuery, "id").From("tree")));
    }

    /// <summary>
    /// Checks that subquery in from requires an alias.
    /// </summary>
    [Fact]
    public void SubqueryInFromRequiresAnAlias()
    {
        var subQuery = new SelectQuery().From("orders");
        Assert.Equal("SELECT * FROM (SELECT * FROM `orders`) AS `o`", GetMySql(new SelectQuery().From(subQuery, "o")));
        Assert.Throws<ArgumentException>(() => new SelectQuery().From(subQuery, ""));
    }

    /// <summary>
    /// Checks that as creates a new object, so the column keeps no alias elsewhere; values and subqueries are selected as expressions, and names and expressions go in separate Select calls.
    /// </summary>
    [Fact]
    public void AliasesDoNotChangeTheColumn()
    {
        TestTableMap orders = new("orders", "o", "id", "total");
        AliasedExpression amount = orders["total"].As("amount");
        Assert.Equal("SELECT `o`.`id`, `o`.`total` AS `amount` FROM `orders` AS `o`", GetMySql(new SelectQuery().Select(orders["id"], amount).From(orders)));
        Assert.Equal("SELECT `o`.`total` FROM `orders` AS `o`", GetMySql(new SelectQuery().Select(orders["total"]).From(orders)));

        SelectQuery countQuery = new SelectQuery().SelectCount().From("users");
        Assert.Equal("SELECT `o`.`id`, @p0 AS `answer`, (SELECT COUNT(*) FROM `users`) AS `users` FROM `orders` AS `o`", GetMySql(new SelectQuery().Select("o.id").Select(SqlExpression.Value(42).As("answer"), SqlExpression.Value(countQuery).As("users")).From(orders)));
        Assert.Throws<ArgumentException>(() => orders["id"].As(" "));
    }

    /// <summary>
    /// Checks that where and Having set the condition of the query: a second call replaces the first, the lambda forms receive the current condition and return the one to use,
    /// an empty condition removes it, and the query keeps the collection passed, so adding to it changes the condition passed.
    /// </summary>
    [Fact]
    public void WhereAndHavingSetTheCondition()
    {
        PredicateCollection first = new PredicateCollection().AddComparison("a", 1);
        PredicateCollection second = new PredicateCollection().AddComparison("b", 2).AddComparisonOr("c", 3);
        Assert.Equal("SELECT * FROM `t` WHERE `b` = @p0 OR `c` = @p1", GetMySql(new SelectQuery().From("t").Where(first).Where(second)));

        //per unire due condizioni ne costruisco una sola con una collezione padre, tra parentesi quella con più condizioni
        Assert.Equal("SELECT * FROM `t` WHERE `a` = @p0 AND (`b` = @p1 OR `c` = @p2)", GetMySql(new SelectQuery().From("t").Where(new PredicateCollection().Add(first).Add(second))));

        //la query tiene la collezione passata: aggiungere a GetWhere la cambia
        SelectQuery same = new SelectQuery().From("t").Where(first);
        Assert.Same(first, same.GetWhere());
        same.GetWhere().AddComparison("d", 4);
        Assert.Equal(2, first.Count);

        //la funzione riceve la condizione attuale e restituisce quella da usare
        Assert.Equal("SELECT * FROM `t` WHERE `a` = @p0 AND `b` IS NULL", GetMySql(new SelectQuery().From("t").Where(w => w.AddComparison("a", 1)).Where(w => w.AddIsNull("b"))));
        Assert.Equal("SELECT * FROM `t` WHERE `z` = @p0", GetMySql(new SelectQuery().From("t").Where(w => w.AddComparison("a", 1)).Where(_ => new PredicateCollection().AddComparison("z", 9))));

        //una condizione vuota toglie la condizione della query
        Assert.Equal("SELECT * FROM `t`", GetMySql(new SelectQuery().From("t").Where(new PredicateCollection().AddComparison("a", 1)).Where(new PredicateCollection())));

        //lo stesso vale per HAVING
        SelectQuery totalsQuery = new SelectQuery().Select("k").From("t").GroupBy("k").Having(new PredicateCollection().AddComparison(SqlExpression.Count(), 1, Operator.GreaterThan)).Having(h => h.AddComparison(SqlExpression.Sum("q"), 10, Operator.LessThan));
        Assert.Equal("SELECT `k` FROM `t` GROUP BY `k` HAVING COUNT(*) > @p0 AND SUM(`q`) < @p1", GetMySql(totalsQuery));
        Assert.Equal("SELECT `k` FROM `t` GROUP BY `k` HAVING SUM(`q`) < @p0", GetMySql(totalsQuery.Having(new PredicateCollection().AddComparison(SqlExpression.Sum("q"), 10, Operator.LessThan))));
        Assert.Equal("SELECT `k` FROM `t` GROUP BY `k`", GetMySql(totalsQuery.Having(new PredicateCollection())));
    }
}
