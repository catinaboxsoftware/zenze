using System;
using System.Collections.Generic;
using Xunit;
using Zenze.Providers.MySql.Indexes;
using Zenze.Queries.Clauses;
using Zenze.Queries.Predicates;
using Zenze.Queries.Statements;
using Zenze.Tests.Support;
using static Zenze.Queries.Expressions.SqlExpression;
using static Zenze.Tests.Support.Sql;

namespace Zenze.Tests;

/// <summary>
/// Protects the SQL written for INSERT, UPDATE and DELETE and their protections against incomplete or unsafe queries.
/// </summary>
public sealed class DataChangeQueryTests
{
    /// <summary>
    /// Inserts more rows with parameters and expressions, or the rows of a query, and returns columns of the inserted rows where RETURNING exists (not on MySQL); the values of each row follow the columns of the first row by name, and a row with other columns is refused.
    /// </summary>
    [Fact]
    public void InsertWritesRowsOrQuery()
    {
        InsertQuery rowsQuery = new InsertQuery().Into("users").Values(("id", 1), ("email", "a@x.it"), ("created_at", CurrentTimestamp())).NextRow().Values(("id", 2), ("email", "b@x.it"), ("created_at", CurrentTimestamp()));
        Assert.Equal("INSERT INTO `users` (`id`, `email`, `created_at`) VALUES (@p0, @p1, CURRENT_TIMESTAMP), (@p2, @p3, CURRENT_TIMESTAMP)", GetMySql(rowsQuery));

        //aggiungo una riga per elemento, anche dopo righe scritte con Values e con le colonne delle mappe
        TestTableMap users = new("users", null, "id", "email");
        InsertQuery itemsQuery = new InsertQuery().Into("users").Values(("id", 1), ("email", "a")).Rows(new[] { (2, "b"), (3, "c") }, (row, item) => row.Value(users["id"], item.Item1).Value(users["email"], item.Item2));
        Assert.Equal("INSERT INTO `users` (`id`, `email`) VALUES (@p0, @p1), (@p2, @p3), (@p4, @p5)", GetMySql(itemsQuery));
        Assert.Equal(new object?[] { 1, "a", 2, "b", 3, "c" }, GetMySqlParameters(itemsQuery).Values);
        Assert.Equal("INSERT INTO `users` (`id`) VALUES (@p0), (@p1)", GetMySql(new InsertQuery().Into("users").Rows(new[] { 1, 2 }, id => [("id", id)])));
        Assert.Throws<InvalidOperationException>(() => GetMySql(new InsertQuery().Into("users").Rows(Array.Empty<int>(), id => [("id", id)])));

        //leggo la sequenza di Rows quando costruisco la query, quindi con gli elementi aggiunti dopo; Values dopo Rows apre una riga nuova, e NextRow prima di Rows non lascia una riga vuota
        List<int> ids = [1];
        InsertQuery lateItemsQuery = new InsertQuery().Into("users").Rows(ids, id => [("id", id)]).Values(("id", 9)).NextRow().Rows(ids, id => [("id", id + 100)]);
        ids.Add(2);
        Assert.Equal(new object?[] { 1, 2, 9, 101, 102 }, GetMySqlParameters(lateItemsQuery).Values);
        Assert.Throws<InvalidOperationException>(() => GetMySql(new InsertQuery().Into("users").Rows(new[] { 1 }, id => [("id", id), ("ID", id)])));

        //abbino i valori delle righe successive alle colonne della prima per nome, in qualsiasi ordine
        InsertQuery reorderedQuery = new InsertQuery().Into("users").Values(("id", 1), ("email", "a")).NextRow().Values(("email", "b"), ("id", 2));
        Assert.Equal("INSERT INTO `users` (`id`, `email`) VALUES (@p0, @p1), (@p2, @p3)", GetMySql(reorderedQuery));
        Assert.Equal(new object?[] { 1, "a", 2, "b" }, GetMySqlParameters(reorderedQuery).Values);

        InsertQuery insertSelectQuery = new InsertQuery().Into("archive").Select(new SelectQuery().Select("id").From("users"), "id");
        Assert.Equal("INSERT INTO \"archive\" (\"id\") SELECT \"id\" FROM \"users\"", GetAnsiSql(insertSelectQuery));

        InsertQuery returningQuery = new InsertQuery().Into("users").Values(("email", "a@x.it")).NextRow().Values(("email", "b@x.it")).Returning("id", "created_at");
        Assert.Equal("INSERT INTO \"users\" (\"email\") VALUES (@p0), (@p1) RETURNING \"id\", \"created_at\"", GetAnsiSql(returningQuery));
        Assert.Throws<NotSupportedException>(() => GetMySql(returningQuery));

        //rifiuto le righe con colonne diverse dalla prima, una colonna ripetuta, una riga vuota e un INSERT senza righe
        Assert.Throws<InvalidOperationException>(() => GetMySql(new InsertQuery().Into("users").Values(("id", 1), ("email", "a")).NextRow().Values(("id", 2))));
        Assert.Throws<InvalidOperationException>(() => GetMySql(new InsertQuery().Into("users").Values(("id", 1)).NextRow().Values(("id", 2), ("email", "b"))));
        Assert.Throws<ArgumentException>(() => new InsertQuery().Into("users").Values(("id", 1), ("ID", 2)));
        Assert.Throws<InvalidOperationException>(() => new InsertQuery().Into("users").NextRow());
        Assert.Throws<InvalidOperationException>(() => GetMySql(new InsertQuery().Into("users").Values(("id", 1)).NextRow()));
        Assert.Throws<InvalidOperationException>(() => GetMySql(new InsertQuery().Into("users")));
    }

    /// <summary>
    /// Checks that the conflict handling depends on the dialect: row alias in MySQL, EXCLUDED in standard SQL, and a no-op update in MySQL to ignore duplicates.
    /// </summary>
    [Fact]
    public void InsertConflictDependsOnTheDialect()
    {
        InsertQuery upsertQuery = new InsertQuery().Into("users").Values(("id", 1), ("email", "a@x.it")).OnConflictUpdate(["id"], "email");
        Assert.EndsWith("VALUES (@p0, @p1) AS `new` ON DUPLICATE KEY UPDATE `email` = `new`.`email`", GetMySql(upsertQuery));
        Assert.EndsWith("VALUES (@p0, @p1) ON CONFLICT (\"id\") DO UPDATE SET \"email\" = EXCLUDED.\"email\"", GetAnsiSql(upsertQuery));

        InsertQuery ignoreQuery = new InsertQuery().Into("users").Values(("id", 1), ("email", "a@x.it")).OnConflictIgnore();
        Assert.EndsWith("VALUES (@p0, @p1) ON DUPLICATE KEY UPDATE `users`.`id` = `users`.`id`", GetMySql(ignoreQuery));
        Assert.EndsWith("VALUES (@p0, @p1) ON CONFLICT DO NOTHING", GetAnsiSql(ignoreQuery));

        InsertQuery ignoreFromSelectQuery = new InsertQuery().Into("users").Select(new SelectQuery().Select("id").From("staging"), "id").OnConflictIgnore("id");
        Assert.Equal("INSERT INTO `users` (`id`) SELECT `id` FROM `staging` ON DUPLICATE KEY UPDATE `users`.`id` = `users`.`id`", GetMySql(ignoreFromSelectQuery));
        Assert.Equal("INSERT INTO \"users\" (\"id\") SELECT \"id\" FROM \"staging\" ON CONFLICT (\"id\") DO NOTHING", GetAnsiSql(ignoreFromSelectQuery));

        InsertQuery upsertFromSelectQuery = new InsertQuery().Into("users").Select(new SelectQuery().Select("id").From("t"), "id").OnConflictUpdate(["id"], "id");
        Assert.Throws<NotSupportedException>(() => GetMySql(upsertFromSelectQuery));
    }

    /// <summary>
    /// Checks that UPDATE writes the assignments after the tables; joins, ORDER BY and LIMIT are written by MySQL and refused by standard SQL.
    /// </summary>
    [Fact]
    public void UpdateWritesAssignmentsJoinsAndLimit()
    {
        UpdateQuery limitedQuery = new UpdateQuery().Update("orders").Set("status", "sent").Set("updated_at", CurrentTimestamp()).OrderBy("id", SortDirection.Descending).Limit(10);
        limitedQuery.GetWhere().AddComparison("status", "paid");
        Assert.Equal("UPDATE `orders` SET `status` = @p0, `updated_at` = CURRENT_TIMESTAMP WHERE `status` = @p1 ORDER BY `id` DESC LIMIT 10", GetMySql(limitedQuery));
        Assert.Throws<NotSupportedException>(() => GetAnsiSql(limitedQuery));

        UpdateQuery joinedQuery = new UpdateQuery().Update("orders", "o").InnerJoin(("users", "u"), "id", "o.user_id").Set("o.country", Column("u.country"));
        joinedQuery.GetWhere().AddIsNull("o.country");
        Assert.Equal("UPDATE `orders` AS `o` INNER JOIN `users` AS `u` ON `u`.`id` = `o`.`user_id` SET `o`.`country` = `u`.`country` WHERE `o`.`country` IS NULL", GetMySql(joinedQuery));
        Assert.Throws<NotSupportedException>(() => GetAnsiSql(joinedQuery));
        Assert.Throws<InvalidOperationException>(() => GetMySql(joinedQuery.Limit(1)));

        TestTableMap users = new("users", "u", "email");
        UpdateQuery mappedQuery = new UpdateQuery().Update(users).Set(users["email"], "a@x.it").WithoutWhere();
        Assert.Equal("UPDATE \"users\" AS \"u\" SET \"email\" = @p0", GetAnsiSql(mappedQuery));
    }

    /// <summary>
    /// Checks that DELETE on one table, and with joins in MySQL, where the rows are deleted from the first table.
    /// </summary>
    [Fact]
    public void DeleteWritesSingleTableOrJoinedTarget()
    {
        DeleteQuery singleQuery = new DeleteQuery().From("sessions");
        singleQuery.GetWhere().AddComparison("expires_at", CurrentTimestamp(), Operator.LessThan);
        Assert.Equal("DELETE FROM \"sessions\" WHERE \"expires_at\" < CURRENT_TIMESTAMP", GetAnsiSql(singleQuery));

        DeleteQuery joinedQuery = new DeleteQuery().From("orders", "o").InnerJoin(("users", "u"), "id", "o.user_id");
        joinedQuery.GetWhere().AddComparison("u.country", "FR");
        Assert.Equal("DELETE `o` FROM `orders` AS `o` INNER JOIN `users` AS `u` ON `u`.`id` = `o`.`user_id` WHERE `u`.`country` = @p0", GetMySql(joinedQuery));
        Assert.Throws<InvalidOperationException>(() => GetMySql(new DeleteQuery().From("sessions").AddTableHint("sessions", IndexHint.Force("idx")).WithoutWhere()));
    }

    /// <summary>
    /// Checks that UPDATE and DELETE without WHERE conditions are refused unless every row is explicitly allowed.
    /// </summary>
    [Fact]
    public void UpdateAndDeleteWithoutConditionsAreRefused()
    {
        Assert.Throws<InvalidOperationException>(() => GetMySql(new DeleteQuery().From("sessions")));
        Assert.Throws<InvalidOperationException>(() => GetMySql(new UpdateQuery().Update("users").Set("active", false)));
        Assert.Equal("DELETE FROM `sessions`", GetMySql(new DeleteQuery().From("sessions").WithoutWhere()));
    }
}
