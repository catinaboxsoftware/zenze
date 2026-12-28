using System;
using Xunit;
using Zenze.Providers.MariaDb;
using Zenze.Providers.MySql;
using Zenze.Providers.PostgreSql;
using Zenze.Providers.Sqlite;
using Zenze.Queries.Modifiers;
using Zenze.Queries.Statements;

namespace Zenze.Tests;

/// <summary>
/// Protects the native form of Ignore on each database: INSERT IGNORE and UPDATE IGNORE on MySQL and MariaDB, OR IGNORE on SQLite,
/// ON CONFLICT DO NOTHING on PostgreSQL, where an UPDATE that skips rows is refused.
/// </summary>
public sealed class IgnoreTests
{
    /// <summary>
    /// Checks that the INSERT that skips the refused rows is written in the form of each database, after the optimizer hints on MySQL.
    /// </summary>
    [Fact]
    public void WritesTheInsertOfEachDatabase()
    {
        InsertQuery Create() => new InsertQuery().Into("users").Values(("id", 1), ("email", "a")).Ignore();
        Assert.Equal("INSERT IGNORE INTO `users` (`id`, `email`) VALUES (@p0, @p1)", Create().GetQuery(MySqlDialect.Instance).query);
        Assert.Equal("INSERT IGNORE INTO `users` (`id`, `email`) VALUES (@p0, @p1)", Create().GetQuery(MariaDbDialect.Instance).query);
        Assert.Equal("INSERT OR IGNORE INTO \"users\" (\"id\", \"email\") VALUES (@p0, @p1)", Create().GetQuery(SqliteDialect.Instance).query);
        Assert.Equal("INSERT INTO \"users\" (\"id\", \"email\") VALUES (@p0, @p1) ON CONFLICT DO NOTHING RETURNING \"id\"", Create().Returning("id").GetQuery(PostgreSqlDialect.Instance).query);
        Assert.Equal("INSERT /*+ MAX_EXECUTION_TIME(1000) */ IGNORE INTO `users` (`id`, `email`) VALUES (@p0, @p1)", Create().AddHint(OptimizerHint.MaxExecutionTime(1000)).GetQuery(MySqlDialect.Instance).query);

        //una query come fonte non ha bisogno della sottoquery di SQLite, che serve solo con ON CONFLICT
        Assert.Equal("INSERT OR IGNORE INTO \"users\" (\"id\") SELECT \"id\" FROM \"staging\"", new InsertQuery().Into("users").Select(new SelectQuery().Select("id").From("staging"), "id").Ignore().GetQuery(SqliteDialect.Instance).query);
        Assert.Throws<InvalidOperationException>(() => Create().OnConflictIgnore("id").GetQuery(PostgreSqlDialect.Instance));
    }

    /// <summary>
    /// Checks that the UPDATE that skips the refused rows is written with the modifier of the provider: IGNORE on MySQL and MariaDB, OR IGNORE on SQLite.
    /// </summary>
    [Fact]
    public void WritesTheUpdateWithTheModifierOfTheProvider()
    {
        UpdateQuery Create() => new UpdateQuery().Update("users").Set("email", "b").Where(w => w.AddComparison("id", 1));
        Assert.Equal("UPDATE IGNORE `users` SET `email` = @p0 WHERE `id` = @p1", MySqlUpdateQueryExtensions.Ignore(Create()).GetQuery(MySqlDialect.Instance).query);
        Assert.Equal("UPDATE IGNORE `users` SET `email` = @p0 WHERE `id` = @p1", Create().AddModifier(IgnoreModifier.Instance).GetQuery(MariaDbDialect.Instance).query);
        Assert.Equal("UPDATE OR IGNORE \"users\" SET \"email\" = @p0 WHERE \"id\" = @p1", SqliteUpdateQueryExtensions.Ignore(Create()).GetQuery(SqliteDialect.Instance).query);
        Assert.Equal("UPDATE \"users\" SET \"email\" = @p0 WHERE \"id\" = @p1", Create().GetQuery(PostgreSqlDialect.Instance).query);
    }

    /// <summary>
    /// Checks that the DELETE that skips the refused rows is written with the modifier of MySQL and MariaDB, after the optimizer hints and before the target of a DELETE with joins.
    /// </summary>
    [Fact]
    public void WritesTheDeleteWithTheModifierOfMySql()
    {
        DeleteQuery Create() => new DeleteQuery().From("users").Where(w => w.AddComparison("id", 1)).Ignore();
        Assert.Equal("DELETE IGNORE FROM `users` WHERE `id` = @p0", Create().GetQuery(MySqlDialect.Instance).query);
        Assert.Equal("DELETE IGNORE FROM `users` WHERE `id` = @p0", Create().GetQuery(MariaDbDialect.Instance).query);
        Assert.Equal("DELETE /*+ MAX_EXECUTION_TIME(1000) */ IGNORE FROM `users` WHERE `id` = @p0", Create().AddHint(OptimizerHint.MaxExecutionTime(1000)).GetQuery(MySqlDialect.Instance).query);
        Assert.Equal("DELETE IGNORE FROM `users`", new DeleteQuery().From("users").WithoutWhere().Ignore().GetQuery(MySqlDialect.Instance).query);
        Assert.Equal("DELETE IGNORE `o` FROM `orders` AS `o` INNER JOIN `users` AS `u` ON `u`.`id` = `o`.`user_id` WHERE `u`.`country` = @p0", new DeleteQuery().From("orders", "o").InnerJoin(("users", "u"), "id", "o.user_id").Where(w => w.AddComparison("u.country", "FR")).Ignore().GetQuery(MySqlDialect.Instance).query);
    }

    /// <summary>
    /// Checks that a database without the modifier for a statement refuses it when the query is built: UPDATE and DELETE on PostgreSQL, DELETE on SQLite, SELECT everywhere.
    /// </summary>
    [Fact]
    public void RefusesTheModifierWhereTheDatabaseHasNone()
    {
        UpdateQuery update = new UpdateQuery().Update("users").Set("email", "b").Where(w => w.AddComparison("id", 1)).AddModifier(IgnoreModifier.Instance);
        DeleteQuery delete = new DeleteQuery().From("users").Where(w => w.AddComparison("id", 1)).AddModifier(IgnoreModifier.Instance);
        SelectQuery select = new SelectQuery().From("users").AddModifier(IgnoreModifier.Instance);
        Assert.Throws<NotSupportedException>(() => update.GetQuery(PostgreSqlDialect.Instance));
        Assert.Throws<NotSupportedException>(() => delete.GetQuery(PostgreSqlDialect.Instance));
        Assert.Throws<NotSupportedException>(() => delete.GetQuery(SqliteDialect.Instance));
        Assert.Throws<NotSupportedException>(() => select.GetQuery(MySqlDialect.Instance));
        Assert.Throws<NotSupportedException>(() => select.GetQuery(SqliteDialect.Instance));
    }

    /// <summary>
    /// Checks that a modifier already present is not added again, so that Ignore called twice writes one IGNORE, and a null modifier is refused.
    /// </summary>
    [Fact]
    public void AddsAModifierOnlyOnce()
    {
        Assert.Equal("INSERT IGNORE INTO `users` (`id`) VALUES (@p0)", new InsertQuery().Into("users").Values(("id", 1)).Ignore().Ignore().AddModifier(IgnoreModifier.Instance).GetQuery(MySqlDialect.Instance).query);
        IQueryModifier? noModifier = null;
#pragma warning disable CS8604
        Assert.Throws<ArgumentNullException>(() => new InsertQuery().AddModifier(noModifier));
#pragma warning restore CS8604
    }
}
