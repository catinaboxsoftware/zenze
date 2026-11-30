using System;
using System.Threading.Tasks;
using Xunit;
using Zenze.Orm;
using Zenze.Providers.MySql;
using Zenze.Providers.PostgreSql;
using Zenze.Queries;
using Zenze.Queries.Mapping;
using Zenze.Queries.Predicates;
using Zenze.Scaffolding.Templates;
using Zenze.Tests.Support;

namespace Zenze.Tests;

/// <summary>
/// Protects the schema of the table maps: written before the table name only when set, also in the references to the columns of a table without alias,
/// taken by the crudders and maps of a factory from its default schema, and kept by the crudders created on a map created before.
/// </summary>
public sealed class SchemaTests
{
    /// <summary>
    /// A map with a schema writes it before the table in every dialect, the columns use the alias or the qualified name, and the inserts write it too.
    /// </summary>
    [Fact]
    public void WritesTheSchemaBeforeTheTable()
    {
        TemplateTableMap aliased = new("t", "shop");
        SelectQuery aliasedQuery = new SelectQuery().Select(aliased.Id).From(aliased);
        Assert.Equal("SELECT `t`.`id` FROM `shop`.`template` AS `t`", Sql.GetMySql(aliasedQuery));
        Assert.Equal("SELECT \"t\".\"id\" FROM \"shop\".\"template\" AS \"t\"", aliasedQuery.GetQuery(PostgreSqlDialect.Instance).query);

        TemplateTableMap plain = new(null, "shop");
        Assert.Equal("SELECT `shop`.`template`.`id` FROM `shop`.`template`", Sql.GetMySql(new SelectQuery().Select(plain.Id).From(plain)));
        Assert.Equal("SELECT `template`.`id` FROM `template`", Sql.GetMySql(new SelectQuery().Select(new TemplateTableMap().Id).From(new TemplateTableMap())));
        Assert.StartsWith("INSERT INTO `shop`.`template` (`name`)", Sql.GetMySql(new InsertQuery().Into(plain).Values(("name", "a"))));

        Assert.Throws<ArgumentException>(() => new TemplateTableMap("t", " "));
        Assert.Throws<ArgumentException>(() => new TemplateTableMap("t", "shop.archive"));
        Assert.Throws<ArgumentException>(() => new TemplateTableMap("t", "shop\\archive"));
        Assert.Throws<ArgumentException>(() => new DatabaseTarget("Server=a", ""));
        Assert.Equal("tenant_1", new DatabaseTarget("Server=a", "tenant_1").Schema);
    }

    /// <summary>
    /// The crudders and maps of a factory take its default schema, unless another one is given; the same table in two schemas can be joined without aliases.
    /// </summary>
    [Fact]
    public async Task FactoryUsesItsDefaultSchema()
    {
        RecordingDbSession recording = new();
        CrudderFactory crudders = new(new QuerySession(recording, MySqlDialect.Instance), null, "tenant_1");

        TemplateCrudder tenantCrudder = crudders.Create<TemplateCrudder>("t");
        Assert.Equal(("tenant_1", "t"), (((ITableMap)tenantCrudder.Table).Schema, ((ITableMap)tenantCrudder.Table).Alias));
        Assert.Null(((ITableMap)crudders.Create<TemplateCrudder>("t", null).Table).Schema);
        Assert.Equal("tenant_1", ((ITableMap)crudders.CreateTableMap<TemplateTableMap>()).Schema);
        Assert.Equal("common", ((ITableMap)crudders.CreateTableMap<TemplateTableMap>("c", "common")).Schema);
        Assert.Equal("archive", ((ITableMap)TableMapFactory.Create<TemplateTableMap>(null, "archive")).Schema);

        await tenantCrudder.SelectByPrimaryKeyAsync(1);
        Assert.Contains("FROM `tenant_1`.`template` AS `t` WHERE `t`.`id` = @p0", recording.Sql[0]);

        //unisco la stessa tabella di due schemi senza alias: i nomi qualificati la distinguono
        TemplateCrudder plainCrudder = crudders.Create<TemplateCrudder>();
        TemplateTableMap common = crudders.CreateTableMap<TemplateTableMap>(null, "common");
        await plainCrudder.JoinTableMap(common, plainCrudder.Table.Name, common.Name).SelectAllAsync();
        Assert.Contains("FROM `tenant_1`.`template` INNER JOIN `common`.`template` ON `common`.`template`.`name` = `tenant_1`.`template`.`name`", recording.Sql[1]);
    }

    /// <summary>
    /// A crudder created on a map created before uses that same map, with its alias and schema, and the hooks of the factory.
    /// </summary>
    [Fact]
    public async Task CrudderUsesAnExistingTableMap()
    {
        RecordingDbSession recording = new();
        CrudderFactory crudders = new(new QuerySession(recording, MySqlDialect.Instance), [new NoHook()]);
        TemplateTableMap existing = TableMapFactory.Create<TemplateTableMap>("x", "tenant_2");
        PredicateCollection where = new PredicateCollection().AddComparison(existing.Name, "a");

        TemplateCrudder crudder = crudders.Create<TemplateCrudder, TemplateTableMap>(existing);
        Assert.Same(existing, crudder.Table);
        Assert.Empty(typeof(TemplateCrudder).GetConstructors());
        Assert.IsType<NoHook>(Assert.Single(crudder.Hooks));

        await crudder.SelectWhereAsync(where);
        Assert.Contains("FROM `tenant_2`.`template` AS `x` WHERE `x`.`name` = @p0", recording.Sql[0]);
    }
}
