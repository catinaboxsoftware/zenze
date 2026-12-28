using System;
using System.Linq;
using System.Threading.Tasks;
using Xunit;
using Zenze.Orm;
using Zenze.Orm.MySql;
using Zenze.Providers.MySql;
using Zenze.Queries.Clauses;
using Zenze.Queries.Modifiers;
using Zenze.Queries.Predicates;
using Zenze.Queries.Sessions;
using Zenze.TestFixtures;
using Zenze.Tests.Support;

namespace Zenze.Tests;

/// <summary>
/// Protects the behaviour of the crudder that the database cannot show cheaply: splitting large inserts and tagging the queries.
/// </summary>
public sealed class CrudderTests
{
    /// <summary>
    /// Checks that inserting more entities than fit in one command splits them into commands within the parameter limit of the dialect.
    /// </summary>
    [Fact]
    public async Task BulkInsertSplitsCommandsWithinTheParameterLimit()
    {
        RecordingDbSession session = new();
        FixtureCrudder crudder = new CrudderFactory(new QuerySession(session, new SmallParameterLimitDialect())).Create<FixtureCrudder>();

        //due colonne impostate e un limite di 9 parametri: quattro righe per comando
        await crudder.BulkInsertAsync(Enumerable.Range(1, 5).Select(i => new FixtureEntity { Name = $"n{i}", CreatedAt = new DateTime(2026, 1, i) }));

        Assert.Equal(new[] { 4, 1 }, session.Sql.Select(sql => sql.Split("), (").Length).ToArray());
    }

    /// <summary>
    /// Checks that a crudder created with both types on a map made before keeps that map.
    /// </summary>
    [Fact]
    public void CreatesACrudderOnAnExistingMapWithBothTypes()
    {
        CrudderFactory crudders = new(new QuerySession(new RecordingDbSession(), MySqlDialect.Instance));
        FixtureTableMap map = crudders.TableMapFactory.Create<FixtureTableMap>("t");
        Assert.Same(map, crudders.Create<FixtureCrudder, FixtureTableMap>(map).Table);
    }

    /// <summary>
    /// Checks that an insert writes only the columns set and reads the row back, in one statement with RETURNING or on MySQL with LAST_INSERT_ID() and a select by key;
    /// an update writes only the changed columns and reads the row back for the generated column, and without changes runs no query.
    /// </summary>
    [Fact]
    public async Task WritesTheSetColumnsAndReadsTheRowBack()
    {
        RecordingDbSession ansi = new();
        await new CrudderFactory(new QuerySession(ansi, new SmallParameterLimitDialect())).Create<FixtureCrudder>().InsertAsync(new FixtureEntity { Name = "a", CreatedAt = new DateTime(2026, 1, 1) });
        Assert.Equal("/* FixtureCrudder.InsertAsync */ INSERT INTO \"template\" (\"name\", \"created_at\") VALUES (@p0, @p1) RETURNING \"id\", \"name\", \"notes\", \"created_at\", \"status\", \"updated_at\", \"name_length\"", Assert.Single(ansi.Sql));

        RecordingDbSession mySql = new();
        await new CrudderFactory(new QuerySession(mySql, MySqlDialect.Instance)).Create<FixtureCrudder>().InsertAsync(new FixtureEntity { Name = "a", CreatedAt = new DateTime(2026, 1, 1) });
        Assert.Equal("/* FixtureCrudder.InsertAsync */ INSERT INTO `template` (`name`, `created_at`) VALUES (@p0, @p1)", mySql.Sql[0]);
        Assert.Equal("/* FixtureCrudder.InsertAsync */ SELECT LAST_INSERT_ID()", mySql.Sql[1]);
        Assert.StartsWith("/* FixtureCrudder.InsertAsync */ SELECT `template`.`id`, ", mySql.Sql[2]);

        //aggiorno solo la colonna cambiata e rileggo la riga per la colonna generata; senza altre modifiche non eseguo nessuna query
        RecordingDbSession update = new();
        FixtureCrudder crudder = new CrudderFactory(new QuerySession(update, MySqlDialect.Instance)).Create<FixtureCrudder>();
        FixtureEntity entity = new() { Id = 1, Notes = "n" };
        Assert.Equal(1, await crudder.UpdateAsync(entity));
        Assert.Equal(0, await crudder.UpdateAsync(entity));
        Assert.Equal(2, update.Sql.Count);
        Assert.Equal("/* FixtureCrudder.UpdateAsync */ UPDATE `template` SET `notes` = @p0 WHERE `template`.`id` = @p1", update.Sql[0]);
        Assert.StartsWith("/* FixtureCrudder.UpdateAsync */ SELECT ", update.Sql[1]);
    }

    /// <summary>
    /// Checks that queries are tagged with the crudder and the public method, also when it goes through shared base methods; tagging can be turned off. The rows are read with the mapped columns, never with an asterisk.
    /// </summary>
    [Fact]
    public async Task TagsNameThePublicMethod()
    {
        RecordingDbSession session = new();
        FixtureCrudder crudder = new CrudderFactory(new QuerySession(session, new SmallParameterLimitDialect())).Create<FixtureCrudder>();

        await crudder.SelectByPrimaryKeyAsync(1);
        await crudder.SelectAllAsync();
        crudder.TagQueries = false;
        await crudder.CountAsync();

        Assert.StartsWith("/* FixtureCrudder.SelectByPrimaryKeyAsync */ SELECT", session.Sql[0]);
        Assert.StartsWith("/* FixtureCrudder.SelectAllAsync */ SELECT", session.Sql[1]);
        Assert.DoesNotContain("*", session.Sql[1].Replace("/*", "").Replace("*/", ""));
        Assert.StartsWith("SELECT COUNT(*)", session.Sql[2]);
    }

    /// <summary>
    /// Checks that the existence is read with the first key column and LIMIT 1, with or without conditions, tagged with the public method
    /// </summary>
    [Fact]
    public async Task ExistsReadsTheFirstKeyWithLimitOne()
    {
        RecordingDbSession session = new();
        FixtureCrudder crudder = new CrudderFactory(new QuerySession(session, MySqlDialect.Instance)).Create<FixtureCrudder>();

        await crudder.ExistsAsync();
        await crudder.ExistsWhereAsync(new PredicateCollection().AddComparison(crudder.Table.Name, "a"));

        Assert.Equal("/* FixtureCrudder.ExistsAsync */ SELECT `template`.`id` FROM `template` LIMIT 1", session.Sql[0]);
        Assert.Equal("/* FixtureCrudder.ExistsWhereAsync */ SELECT `template`.`id` FROM `template` WHERE `template`.`name` = @p0 LIMIT 1", session.Sql[1]);
    }

    /// <summary>
    /// Checks that the Ignore writes of the provider packages are tagged with their own name, not with the method that calls them nor with the plain write
    /// </summary>
    [Fact]
    public async Task IgnoreExtensionsAreTaggedWithTheirName()
    {
        RecordingDbSession session = new();
        FixtureCrudder crudder = new CrudderFactory(new QuerySession(session, MySqlDialect.Instance)).Create<FixtureCrudder>();

        await MySqlCrudderBaseExtensions.DeleteWhereIgnoreAsync(crudder, new PredicateCollection().AddComparison(crudder.Table.Name, "a"));
        await MySqlCrudderBaseExtensions.DeleteAllIgnoreAsync(crudder);
        await MySqlCrudderBaseExtensions.UpdateIgnoreAsync(crudder, new FixtureEntity { Id = 1, Notes = "n" });

        Assert.StartsWith("/* FixtureCrudder.DeleteWhereIgnoreAsync */ DELETE IGNORE FROM `template`", session.Sql[0]);
        Assert.StartsWith("/* FixtureCrudder.DeleteAllIgnoreAsync */ DELETE IGNORE FROM `template`", session.Sql[1]);
        Assert.StartsWith("/* FixtureCrudder.UpdateIgnoreAsync */ UPDATE IGNORE `template`", session.Sql[2]);
    }

    /// <summary>
    /// Checks that the first entity is read with LIMIT 1, ordered by the columns asked for and then by primary key, tagged with the name of the public method, also for the conditions; with no row it is null.
    /// </summary>
    [Fact]
    public async Task SelectsTheFirstEntityWithLimitOne()
    {
        RecordingDbSession session = new();
        FixtureCrudder crudder = new CrudderFactory(new QuerySession(session, MySqlDialect.Instance)).Create<FixtureCrudder>();

        Assert.Null(await crudder.SelectFirstAsync());
        Assert.Null(await crudder.SelectFirstWhereAsync(new PredicateCollection().AddComparison(crudder.Table.Name, "a"), [(crudder.Table.CreatedAt, SortDirection.Descending)]));

        Assert.StartsWith("/* FixtureCrudder.SelectFirstAsync */ SELECT ", session.Sql[0]);
        Assert.EndsWith(" ORDER BY `template`.`id` ASC LIMIT 1", session.Sql[0]);
        Assert.StartsWith("/* FixtureCrudder.SelectFirstWhereAsync */ SELECT ", session.Sql[1]);
        Assert.Contains(" WHERE `template`.`name` = @p0 ", session.Sql[1]);
        Assert.EndsWith(" ORDER BY `template`.`created_at` DESC, `template`.`id` ASC LIMIT 1", session.Sql[1]);
    }

    /// <summary>
    /// Checks that a row lock on the first entity needs a transaction, as on the other reads.
    /// </summary>
    [Fact]
    public async Task RefusesTheLockOfTheFirstEntityOutsideATransaction()
    {
        FixtureCrudder crudder = new CrudderFactory(new QuerySession(new RecordingDbSession(), MySqlDialect.Instance)).Create<FixtureCrudder>();
        await Assert.ThrowsAsync<InvalidOperationException>(() => crudder.SelectFirstAsync(lockMode: LockMode.Update));
        await Assert.ThrowsAsync<InvalidOperationException>(() => crudder.SelectFirstWhereAsync(new PredicateCollection(), lockMode: LockMode.Share));
    }
}
