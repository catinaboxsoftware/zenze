using System;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Xunit;
using Zenze.Orm;
using Zenze.Providers.MariaDb;
using Zenze.Providers.MySql;
using Zenze.Providers.PostgreSql;
using Zenze.Queries.Sessions;
using Zenze.TestFixtures;
using Zenze.Tests.Support;

namespace Zenze.Tests;

/// <summary>
/// Protects the registration of Zenze in an application: the session of each scope gets the dialect of its database, the factory gets the registered hooks,
/// a scope disposed synchronously closes its session, and a missing or empty connection string is reported when registering.
/// </summary>
public sealed class HostApplicationBuilderExtensionsTests
{
    /// <summary>
    /// Checks that each extension registers a session with its dialect and a factory with the hooks, one for each scope, disposable also synchronously; a missing or empty connection string throws.
    /// </summary>
    [Fact]
    public async Task RegistersSessionAndFactory()
    {
        HostApplicationBuilder builder = Host.CreateApplicationBuilder();
        builder.Configuration["ConnectionStrings:Default"] = "Host=localhost;Username=app;Password=app";
        builder.AddZenzePostgreSql().AddZenzeOrm();
        builder.Services.AddScoped<ICrudderHook, NoHook>();
        using IHost host = builder.Build();

        await using AsyncServiceScope scope = host.Services.CreateAsyncScope();
        Assert.IsType<PostgreSqlDialect>(scope.ServiceProvider.GetRequiredService<QuerySession>().Dialect);
        FixtureCrudder crudder = scope.ServiceProvider.GetRequiredService<CrudderFactory>().Create<FixtureCrudder>();
        Assert.IsType<NoHook>(Assert.Single(crudder.Hooks));
        await using AsyncServiceScope other = host.Services.CreateAsyncScope();
        Assert.NotSame(scope.ServiceProvider.GetRequiredService<QuerySession>(), other.ServiceProvider.GetRequiredService<QuerySession>());

        HostApplicationBuilder mariaDbBuilder = Host.CreateApplicationBuilder();
        mariaDbBuilder.Configuration["ConnectionStrings:Shop"] = "Server=localhost";
        mariaDbBuilder.AddZenzeMariaDb("Shop");
        using IHost mariaDbHost = mariaDbBuilder.Build();
        await using AsyncServiceScope mariaDbScope = mariaDbHost.Services.CreateAsyncScope();
        Assert.IsType<MariaDbDialect>(mariaDbScope.ServiceProvider.GetRequiredService<QuerySession>().Dialect);

        //senza AddZenzeOrm si registra solo il query builder: la sessione c'è, la factory dei crudder no
        Assert.Null(mariaDbScope.ServiceProvider.GetService<CrudderFactory>());

        //uno scope smaltito in modo sincrono, come nei servizi che non attendono, deve chiudere la sessione senza eccezioni
        using (IServiceScope syncScope = mariaDbHost.Services.CreateScope()) syncScope.ServiceProvider.GetRequiredService<QuerySession>();

        Assert.Throws<InvalidOperationException>(() => Host.CreateApplicationBuilder().AddZenzeMySql("Missing"));
        HostApplicationBuilder emptyBuilder = Host.CreateApplicationBuilder();
        emptyBuilder.Configuration["ConnectionStrings:Default"] = " ";
        Assert.Throws<InvalidOperationException>(() => emptyBuilder.AddZenzeMySql());
    }

    /// <summary>
    /// Checks that the keys registered from the configuration and the keys resolved at runtime give factories with their default schema; the keys on the same server share
    /// the session of the scope and the data source of the application, another scope gets another session.
    /// </summary>
    [Fact]
    public async Task RegistersKeyedDatabases()
    {
        HostApplicationBuilder builder = Host.CreateApplicationBuilder();
        builder.Configuration["ConnectionStrings:ServerA"] = "Server=server-a;User ID=app";
        builder.AddKeyedZenzeMariaDb("common", "ServerA", "common");
        //risolvo ogni altra chiave con il suo server e lo schema omonimo, come farebbe un'anagrafica dei tenant
        builder.AddKeyedZenzeMariaDb(KeyedService.AnyKey, (_, key) => new DatabaseTarget(key is string name && name.StartsWith("far_", StringComparison.Ordinal) ? "Server=server-b;User ID=app" : "Server=server-a;User ID=app", key as string));
        builder.AddZenzeOrm();
        using IHost host = builder.Build();

        await using AsyncServiceScope scope = host.Services.CreateAsyncScope();
        CrudderFactory common = scope.ServiceProvider.GetRequiredKeyedService<CrudderFactory>("common");
        CrudderFactory tenant = scope.ServiceProvider.GetRequiredKeyedService<CrudderFactory>("tenant_foo_0042");
        CrudderFactory far = scope.ServiceProvider.GetRequiredKeyedService<CrudderFactory>("far_0001");
        Assert.Equal(("common", "tenant_foo_0042", "far_0001"), (common.TableMapFactory.Schema, tenant.TableMapFactory.Schema, far.TableMapFactory.Schema));
        Assert.Same(common.Session, tenant.Session);
        Assert.NotSame(common.Session, far.Session);
        Assert.IsType<MariaDbDialect>(far.Session.Dialect);

        await using AsyncServiceScope other = host.Services.CreateAsyncScope();
        CrudderFactory otherCommon = other.ServiceProvider.GetRequiredKeyedService<CrudderFactory>("common");
        Assert.NotSame(common.Session, otherCommon.Session);
        ZenzeDataSources dataSources = host.Services.GetRequiredService<ZenzeDataSources>();
        Assert.Same(dataSources.GetSessionFactory(MariaDbDialect.Instance, "Server=server-a;User ID=app", _ => throw new InvalidOperationException("The data source was not kept")).DataSource, dataSources.GetSessionFactory(MariaDbDialect.Instance, "Server=server-a;User ID=app", _ => throw new InvalidOperationException("The data source was not kept")).DataSource);
    }

    /// <summary>
    /// Checks that the database chosen for each scope by a function, e.g. from the tenant of the request, gives the session and the default schema of that scope.
    /// </summary>
    [Fact]
    public async Task RegistersTheDatabaseOfEachScope()
    {
        HostApplicationBuilder builder = Host.CreateApplicationBuilder();
        builder.Services.AddScoped<TenantChoice>();
        builder.AddZenzeMySql(provider => new DatabaseTarget($"Server={provider.GetRequiredService<TenantChoice>().Server};User ID=app", provider.GetRequiredService<TenantChoice>().Schema)).AddZenzeOrm();
        using IHost host = builder.Build();

        await using AsyncServiceScope first = host.Services.CreateAsyncScope();
        first.ServiceProvider.GetRequiredService<TenantChoice>().Schema = "tenant_a";
        CrudderFactory firstCrudders = first.ServiceProvider.GetRequiredService<CrudderFactory>();
        await using AsyncServiceScope second = host.Services.CreateAsyncScope();
        TenantChoice secondChoice = second.ServiceProvider.GetRequiredService<TenantChoice>();
        secondChoice.Server = "server-b";
        secondChoice.Schema = "tenant_b";
        CrudderFactory secondCrudders = second.ServiceProvider.GetRequiredService<CrudderFactory>();

        Assert.Equal(("tenant_a", "tenant_b"), (firstCrudders.TableMapFactory.Schema, secondCrudders.TableMapFactory.Schema));
        Assert.Same(firstCrudders.Session, first.ServiceProvider.GetRequiredService<QuerySession>());
        Assert.Equal("Server=server-b;User ID=app", host.Services.GetRequiredService<ZenzeDataSources>().GetSessionFactory(MySqlDialect.Instance, "Server=server-b;User ID=app", _ => throw new InvalidOperationException("The data source was not kept")).DataSource.ConnectionString);
        Assert.Throws<ArgumentException>(() => new DatabaseTarget(" "));
    }
}
