using System;
using System.Threading.Tasks;
using Xunit;
using Zenze.Orm;
using Zenze.Providers.MySql;
using Zenze.Providers.PostgreSql;
using Zenze.Queries.Mapping;
using Zenze.Queries.Predicates;
using Zenze.Queries.Sessions;
using Zenze.Queries.Statements;
using Zenze.TestFixtures;
using Zenze.Tests.Support;

namespace Zenze.Tests;

/// <summary>
/// Protects the schema of the table maps: written before the table name only when set, also in the references to the columns of a table without alias,
/// taken by the crudders and maps of a factory from its default schema, and kept by the crudders created on a map created before.
/// </summary>
public sealed class SchemaTests
{
    /// <summary>
    /// Checks that a map with a schema writes it before the table in every dialect, the columns use the alias or the qualified name, and the inserts write it too.
    /// </summary>
    [Fact]
    public void WritesTheSchemaBeforeTheTable()
    {
        FixtureTableMap aliased = new("t", "shop");
        SelectQuery aliasedQuery = new SelectQuery().Select(aliased.Id).From(aliased);
        Assert.Equal("SELECT `t`.`id` FROM `shop`.`template` AS `t`", Sql.GetMySql(aliasedQuery));
        Assert.Equal("SELECT \"t\".\"id\" FROM \"shop\".\"template\" AS \"t\"", aliasedQuery.GetQuery(PostgreSqlDialect.Instance).query);

        FixtureTableMap plain = new(null, "shop");
        Assert.Equal("SELECT `shop`.`template`.`id` FROM `shop`.`template`", Sql.GetMySql(new SelectQuery().Select(plain.Id).From(plain)));
        Assert.Equal("SELECT `template`.`id` FROM `template`", Sql.GetMySql(new SelectQuery().Select(new FixtureTableMap().Id).From(new FixtureTableMap())));
        Assert.StartsWith("INSERT INTO `shop`.`template` (`name`)", Sql.GetMySql(new InsertQuery().Into(plain).Values(("name", "a"))));

        Assert.Throws<ArgumentException>(() => new FixtureTableMap("t", " "));
        Assert.Throws<ArgumentException>(() => new FixtureTableMap("t", "shop.archive"));
        Assert.Throws<ArgumentException>(() => new FixtureTableMap("t", "shop\\archive"));
        Assert.Throws<ArgumentException>(() => new DatabaseTarget("Server=a", ""));
        Assert.Equal("tenant_1", new DatabaseTarget("Server=a", "tenant_1").Schema);
    }

    /// <summary>
    /// Checks that the crudders and maps of a factory take its default schema, unless another one is given; the same table in two schemas can be joined without aliases.
    /// </summary>
    [Fact]
    public async Task FactoryUsesItsDefaultSchema()
    {
        RecordingDbSession recording = new();
        QuerySession tenantSession = new(recording, MySqlDialect.Instance);
        CrudderFactory crudders = new(tenantSession, new TableMapFactory(tenantSession, "tenant_1"));

        FixtureCrudder tenantCrudder = crudders.Create<FixtureCrudder>("t");
        Assert.Equal(("tenant_1", "t"), (tenantCrudder.Table.GetSchema(), tenantCrudder.Table.GetAlias()));
        Assert.Null(crudders.Create<FixtureCrudder>("t", null).Table.GetSchema());
        Assert.Equal("tenant_1", crudders.TableMapFactory.Create<FixtureTableMap>().GetSchema());
        Assert.Equal("common", crudders.TableMapFactory.Create<FixtureTableMap>("c", "common").GetSchema());
        Assert.Equal("archive", new TableMapFactory().Create<FixtureTableMap>(null, "archive").GetSchema());

        await tenantCrudder.SelectByPrimaryKeyAsync(1);
        Assert.Contains("FROM `tenant_1`.`template` AS `t` WHERE `t`.`id` = @p0", recording.Sql[0]);

        //unisco la stessa tabella di due schemi senza alias: i nomi qualificati la distinguono
        FixtureCrudder plainCrudder = crudders.Create<FixtureCrudder>();
        FixtureTableMap common = crudders.TableMapFactory.Create<FixtureTableMap>(null, "common");
        await plainCrudder.JoinTableMap(common, plainCrudder.Table.Name, common.Name).SelectAllAsync();
        Assert.Contains("FROM `tenant_1`.`template` INNER JOIN `common`.`template` ON `common`.`template`.`name` = `tenant_1`.`template`.`name`", recording.Sql[1]);
    }

    /// <summary>
    /// Checks that a crudder created on a map created before uses that same map, with its alias and schema, and the hooks of the factory.
    /// </summary>
    [Fact]
    public async Task CrudderUsesAnExistingTableMap()
    {
        RecordingDbSession recording = new();
        CrudderFactory crudders = new(new QuerySession(recording, MySqlDialect.Instance), hooks: [new NoHook()]);
        FixtureTableMap existing = new TableMapFactory().Create<FixtureTableMap>("x", "tenant_2");
        PredicateCollection where = new PredicateCollection().AddComparison(existing.Name, "a");

        FixtureCrudder crudder = crudders.Create<FixtureCrudder, FixtureTableMap>(existing);
        Assert.Same(existing, crudder.Table);
        Assert.Empty(typeof(FixtureCrudder).GetConstructors());
        Assert.IsType<NoHook>(Assert.Single(crudder.Hooks));

        await crudder.SelectWhereAsync(where);
        Assert.Contains("FROM `tenant_2`.`template` AS `x` WHERE `x`.`name` = @p0", recording.Sql[0]);
    }
}
