using System;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using Zenze.Orm;
using Zenze.Providers.MySql;
using Zenze.Queries;
using Zenze.Queries.Mapping;
using Zenze.TestFixtures;
using Zenze.Tests.Support;

namespace Zenze.Tests;

/// <summary>
/// Protects scoped schema resolution and the precedence of explicitly supplied maps
/// </summary>
public sealed class SchemaResolutionTests
{
    /// <summary>
    /// Resolves schema references using the current service scope without mutating maps created in another scope
    /// </summary>
    [Fact]
    public void ResolvesSchemasWithTheCurrentScope()
    {
        ServiceCollection services = new();
        services.AddScoped<TenantChoice>();
        services.AddScoped(_ => new QuerySession(new RecordingDbSession(), MySqlDialect.Instance));
        services.AddScoped(_ => new DatabaseTarget("Server=unused", "tenant_#"));
        services.AddZenzeOrm((provider, context) => context.SchemaReference.Replace("#", provider.GetRequiredService<TenantChoice>().Server));
        using ServiceProvider provider = services.BuildServiceProvider();
        using IServiceScope first = provider.CreateScope();
        first.ServiceProvider.GetRequiredService<TenantChoice>().Server = "123";
        CrudderFactory firstFactory = first.ServiceProvider.GetRequiredService<CrudderFactory>();
        Assert.Same(first.ServiceProvider.GetRequiredService<TableMapFactory>(), firstFactory.TableMapFactory);
        FixtureTableMap firstMap = firstFactory.CreateTableMap<FixtureTableMap>();
        Assert.Equal("tenant_123", ((ITableMap)firstMap).Schema);
        Assert.Equal("tenant_123", ((ITableMap)firstFactory.Create<FixtureCrudder>().Table).Schema);
        Assert.Null(((ITableMap)firstFactory.CreateTableMap<FixtureTableMap>(null, null)).Schema);
        using IServiceScope second = provider.CreateScope();
        second.ServiceProvider.GetRequiredService<TenantChoice>().Server = "456";
        Assert.Equal("tenant_456", ((ITableMap)second.ServiceProvider.GetRequiredService<CrudderFactory>().CreateTableMap<FixtureTableMap>()).Schema);
        Assert.Equal("tenant_123", ((ITableMap)firstMap).Schema);
        Assert.Throws<ArgumentException>(() => new CrudderFactory(new QuerySession(new RecordingDbSession(), MySqlDialect.Instance), schema: "tenant_#", resolveSchema: _ => "").CreateTableMap<FixtureTableMap>());
        FixtureTableMap shared = new("s", "shared");
        Assert.Same(shared, firstFactory.Create<FixtureCrudder, FixtureTableMap>(shared).Table);
        Assert.Equal("tenant_#", ((ITableMap)new CrudderFactory(new QuerySession(new RecordingDbSession(), MySqlDialect.Instance), schema: "tenant_#").CreateTableMap<FixtureTableMap>()).Schema);
    }

    /// <summary>
    /// Shares table map factories with keyed crudders and supports map-only registration in the current scope
    /// </summary>
    [Fact]
    public void SharesScopedFactoriesForDefaultAndKeyedDatabases()
    {
        ServiceCollection services = new();
        services.AddScoped<TenantChoice>();
        services.AddScoped(_ => new QuerySession(new RecordingDbSession(), MySqlDialect.Instance));
        services.AddScoped(_ => new DatabaseTarget("Server=default", "tenant_#"));
        services.AddKeyedScoped("other", (_, _) => new QuerySession(new RecordingDbSession(), MySqlDialect.Instance));
        services.AddKeyedScoped("other", (_, _) => new DatabaseTarget("Server=other", "shared_#"));
        services.AddZenzeTableMaps((provider, context) => context.SchemaReference.Replace("#", provider.GetRequiredService<TenantChoice>().Server));
        services.AddZenzeOrm();
        using ServiceProvider provider = services.BuildServiceProvider();
        using IServiceScope first = provider.CreateScope();
        first.ServiceProvider.GetRequiredService<TenantChoice>().Server = "123";
        TableMapFactory maps = first.ServiceProvider.GetRequiredService<TableMapFactory>();
        TableMapFactory keyedMaps = first.ServiceProvider.GetRequiredKeyedService<TableMapFactory>("other");
        Assert.Same(maps, first.ServiceProvider.GetRequiredService<CrudderFactory>().TableMapFactory);
        Assert.Same(keyedMaps, first.ServiceProvider.GetRequiredKeyedService<CrudderFactory>("other").TableMapFactory);
        Assert.Same(first.ServiceProvider.GetRequiredService<QuerySession>(), maps.Session);
        Assert.Same(first.ServiceProvider.GetRequiredKeyedService<QuerySession>("other"), keyedMaps.Session);
        Assert.Equal("tenant_123", ((ITableMap)maps.Create<FixtureTableMap>()).Schema);
        Assert.Equal("shared_123", ((ITableMap)keyedMaps.Create<FixtureTableMap>()).Schema);
        using IServiceScope second = provider.CreateScope();
        Assert.NotSame(maps, second.ServiceProvider.GetRequiredService<TableMapFactory>());
    }
}
