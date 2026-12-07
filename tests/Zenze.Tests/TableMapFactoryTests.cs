using System;
using System.Collections.Generic;
using Xunit;
using Zenze.Orm;
using Zenze.Providers.MySql;
using Zenze.Queries;
using Zenze.Queries.Mapping;
using Zenze.TestFixtures;
using Zenze.Tests.Support;

namespace Zenze.Tests;

/// <summary>
/// Protects schema resolution ownership and caller context when factories create table maps
/// </summary>
public sealed class TableMapFactoryTests
{
    /// <summary>
    /// Resolves root references once and inherits internal schemas without resolving physical names again
    /// </summary>
    [Fact]
    public void ResolvesReferencesOnceAndPreservesExplicitNull()
    {
        List<SchemaResolutionContext> requests = [];
        TableMapFactory factory = new(schema: "tenant_#", resolveSchema: context =>
        {
            requests.Add(context);
            return context.SchemaReference.Replace("#", "123");
        });
        FixtureTableMap root = factory.Create<FixtureTableMap>("root");
        SchemaResolutionContext first = Assert.Single(requests);
        Assert.Equal("tenant_#", first.SchemaReference);
        Assert.Null(first.CallerTable);
        Assert.Null(first.Session);
        FixtureTableMap related = factory.Create<FixtureTableMap>("related", root);
        Assert.Equal("tenant_123", ((ITableMap)related).Schema);
        Assert.Single(requests);
        Assert.NotSame(related, factory.Create<FixtureTableMap>("related", root));
        Assert.Null(((ITableMap)factory.Create<FixtureTableMap>(null, (string?)null)).Schema);
        Assert.Single(requests);
        FixtureTableMap explicitMap = factory.Create<FixtureTableMap>("shared", "common", root);
        Assert.Same(root, requests[1].CallerTable);
        Assert.Equal("common", ((ITableMap)explicitMap).Schema);
        Assert.Throws<ArgumentException>(() => factory.Create<FixtureTableMap>(null, "invalid.schema"));
    }

    /// <summary>
    /// Refuses a missing calling table instead of silently binding a null schema to the table overload
    /// </summary>
    [Fact]
    public void RefusesAMissingCallingTable()
    {
        TableMapFactory factory = new();
        ITableMap? missing = null;
#pragma warning disable CS8604
        Assert.Throws<ArgumentNullException>(() => factory.Create<FixtureTableMap>("x", missing));
        Assert.Throws<ArgumentNullException>(() => factory.Create<FixtureTableMap>("x", "common", missing));
#pragma warning restore CS8604
    }

    /// <summary>
    /// Passes the executing session and resolved caller map to cross-schema requests while keeping supplied maps unchanged
    /// </summary>
    [Fact]
    public void SharesTheResolverContextWithCrudders()
    {
        using QuerySession session = new(new RecordingDbSession(), MySqlDialect.Instance);
        List<SchemaResolutionContext> requests = [];
        TableMapFactory tableMapFactory = new(session, resolveSchema: context =>
        {
            requests.Add(context);
            return context.CallerTable?.Schema == "tenant_123" ? "shared_123" : context.SchemaReference;
        });
        CrudderFactory crudders = new(session, tableMapFactory, []);
        FixtureTableMap caller = new("source", "tenant_123");
        FixtureCrudder crudder = crudders.Create<FixtureCrudder, FixtureTableMap>(caller);
        Assert.Same(caller, crudder.Table);
        Assert.Same(tableMapFactory, crudders.TableMapFactory);
        Assert.Empty(requests);
        FixtureTableMap related = tableMapFactory.Create<FixtureTableMap>("target", "shared", caller);
        Assert.Equal("shared_123", ((ITableMap)related).Schema);
        SchemaResolutionContext request = Assert.Single(requests);
        Assert.Same(session, request.Session);
        Assert.Same(caller, request.CallerTable);
        Assert.Equal("shared", request.SchemaReference);
        Assert.Equal("tenant_123", ((ITableMap)caller).Schema);
        using QuerySession otherSession = new(new RecordingDbSession(), MySqlDialect.Instance);
        Assert.Throws<ArgumentException>(() => new CrudderFactory(otherSession, tableMapFactory, []));
    }
}
