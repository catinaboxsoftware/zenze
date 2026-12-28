using System;
using Xunit;
using Zenze.Providers.MariaDb;
using Zenze.Queries.Expressions;
using Zenze.Queries.Modifiers;
using Zenze.Queries.Statements;

namespace Zenze.Tests;

/// <summary>
/// Protects the SQL that MariaDB writes differently from MySQL: the upsert with VALUES(), also after a query, RETURNING and the shared lock; GROUPING(), CUBE and GROUPING SETS are refused.
/// </summary>
public sealed class MariaDbDialectTests
{
    /// <summary>
    /// Checks that the upsert reads the new values with VALUES(), also from a query, RETURNING is written, and a shared lock with NOWAIT stays LOCK IN SHARE MODE.
    /// </summary>
    [Fact]
    public void WritesTheMariaDbSyntax()
    {
        Assert.Equal("INSERT INTO `users` (`id`, `email`) VALUES (@p0, @p1) ON DUPLICATE KEY UPDATE `email` = VALUES(`email`)", new InsertQuery().Into("users").Values(("id", 1), ("email", "a")).OnConflictUpdate(["id"], "email").GetQuery(MariaDbDialect.Instance).query);
        Assert.Equal("INSERT INTO `users` (`id`) SELECT `id` FROM `staging` ON DUPLICATE KEY UPDATE `id` = VALUES(`id`)", new InsertQuery().Into("users").Select(new SelectQuery().Select("id").From("staging"), "id").OnConflictUpdate(["id"], "id").GetQuery(MariaDbDialect.Instance).query);
        Assert.Equal("INSERT INTO `users` (`email`) VALUES (@p0) RETURNING `id`, `email`", new InsertQuery().Into("users").Values(("email", "a")).Returning("id", "email").GetQuery(MariaDbDialect.Instance).query);
        Assert.Equal("SELECT * FROM `users` LOCK IN SHARE MODE NOWAIT", new SelectQuery().From("users").ForShare(LockWait.NoWait).GetQuery(MariaDbDialect.Instance).query);

        //rifiuto GROUPING(), CUBE e GROUPING SETS, che MariaDB non ha
        Assert.Throws<NotSupportedException>(() => new SelectQuery().Select(SqlExpression.Grouping("a").As("g")).From("t").GroupBy("a").WithRollup().GetQuery(MariaDbDialect.Instance));
        Assert.Throws<NotSupportedException>(() => new SelectQuery().From("t").GroupBy("a").WithCube().GetQuery(MariaDbDialect.Instance));
        Assert.Throws<NotSupportedException>(() => new SelectQuery().From("t").GroupingSets(["a"], []).GetQuery(MariaDbDialect.Instance));
    }
}
