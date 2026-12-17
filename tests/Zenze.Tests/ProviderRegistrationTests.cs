using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Xunit;
using Zenze.Ado;
using Zenze.Providers.MariaDb;
using Zenze.Providers.MySql;
using Zenze.Providers.PostgreSql;
using Zenze.Providers.Sqlite;
using Zenze.Providers.SqlServer;
using Zenze.Queries;
using Zenze.Queries.Dialects;
using Zenze.Tests.Support;

namespace Zenze.Tests;

/// <summary>
/// Protects the four ways of registering a database in each provider: by the name of a connection string or by a function, with or without a key;
/// each one gives a session with the dialect of its provider.
/// </summary>
public sealed class ProviderRegistrationTests
{
    /// <summary>
    /// The five dialects name five different databases, none of them Other (MariaDB is not MySQL), and the session repeats the one of its dialect
    /// </summary>
    [Fact]
    public void DialectsNameDifferentProviders()
    {
        SqlDialectBase[] dialects = [MySqlDialect.Instance, MariaDbDialect.Instance, PostgreSqlDialect.Instance, SqliteDialect.Instance, SqlServerDialect.Instance];
        DatabaseProvider[] providers = [.. dialects.Select(dialect => new QuerySession(new RecordingDbSession(), dialect).Provider)];
        Assert.Equal(dialects.Select(dialect => dialect.Provider), providers);
        Assert.Equal(5, providers.Distinct().Count());
        Assert.DoesNotContain(DatabaseProvider.Other, providers);
        Assert.Equal(DatabaseProvider.Other, AnsiSqlDialect.Instance.Provider);
    }


    /// <summary>
    /// Registers a database, builds the application and checks the dialect of the session of a scope
    /// </summary>
    /// <typeparam name="TDialect">The dialect that the session must have</typeparam>
    /// <param name="connectionString">The connection string put in the configuration under the name Default</param>
    /// <param name="register">The registration under test</param>
    /// <param name="key">The key of the registration, or null when it is not keyed</param>
    private static async Task AssertRegistersAsync<TDialect>(string connectionString, Action<IHostApplicationBuilder> register, object? key = null)
        where TDialect : SqlDialectBase
    {
        HostApplicationBuilder builder = Host.CreateApplicationBuilder();
        builder.Configuration["ConnectionStrings:Default"] = connectionString;
        register(builder);
        using IHost host = builder.Build();
        await using AsyncServiceScope scope = host.Services.CreateAsyncScope();
        QuerySession session = key is null ? scope.ServiceProvider.GetRequiredService<QuerySession>() : scope.ServiceProvider.GetRequiredKeyedService<QuerySession>(key);
        Assert.IsType<TDialect>(session.Dialect);
    }

    /// <summary>
    /// MySQL: by connection name, by function, and the keyed forms of both.
    /// </summary>
    [Fact]
    public async Task MySqlRegistersInEveryForm()
    {
        const string connection = "Server=localhost;User ID=app";
        await AssertRegistersAsync<MySqlDialect>(connection, builder => builder.AddZenzeMySql());
        await AssertRegistersAsync<MySqlDialect>(connection, builder => builder.AddZenzeMySql(_ => new DatabaseTarget(connection)));
        await AssertRegistersAsync<MySqlDialect>(connection, builder => builder.AddKeyedZenzeMySql("k", "Default", "shop"), "k");
        await AssertRegistersAsync<MySqlDialect>(connection, builder => builder.AddKeyedZenzeMySql("k", (_, _) => new DatabaseTarget(connection)), "k");
    }

    /// <summary>
    /// MariaDB: by connection name, by function, and the keyed forms of both.
    /// </summary>
    [Fact]
    public async Task MariaDbRegistersInEveryForm()
    {
        const string connection = "Server=localhost;User ID=app";
        await AssertRegistersAsync<MariaDbDialect>(connection, builder => builder.AddZenzeMariaDb());
        await AssertRegistersAsync<MariaDbDialect>(connection, builder => builder.AddZenzeMariaDb(_ => new DatabaseTarget(connection)));
        await AssertRegistersAsync<MariaDbDialect>(connection, builder => builder.AddKeyedZenzeMariaDb("k", "Default", "shop"), "k");
        await AssertRegistersAsync<MariaDbDialect>(connection, builder => builder.AddKeyedZenzeMariaDb("k", (_, _) => new DatabaseTarget(connection)), "k");
    }

    /// <summary>
    /// PostgreSQL: by connection name, by function, and the keyed forms of both.
    /// </summary>
    [Fact]
    public async Task PostgreSqlRegistersInEveryForm()
    {
        const string connection = "Host=localhost;Username=app;Password=app";
        await AssertRegistersAsync<PostgreSqlDialect>(connection, builder => builder.AddZenzePostgreSql());
        await AssertRegistersAsync<PostgreSqlDialect>(connection, builder => builder.AddZenzePostgreSql(_ => new DatabaseTarget(connection)));
        await AssertRegistersAsync<PostgreSqlDialect>(connection, builder => builder.AddKeyedZenzePostgreSql("k", "Default", "shop"), "k");
        await AssertRegistersAsync<PostgreSqlDialect>(connection, builder => builder.AddKeyedZenzePostgreSql("k", (_, _) => new DatabaseTarget(connection)), "k");
    }

    /// <summary>
    /// SQLite: by connection name, by function, and the keyed forms of both.
    /// </summary>
    [Fact]
    public async Task SqliteRegistersInEveryForm()
    {
        const string connection = "Data Source=:memory:";
        await AssertRegistersAsync<SqliteDialect>(connection, builder => builder.AddZenzeSqlite());
        await AssertRegistersAsync<SqliteDialect>(connection, builder => builder.AddZenzeSqlite(_ => new DatabaseTarget(connection)));
        await AssertRegistersAsync<SqliteDialect>(connection, builder => builder.AddKeyedZenzeSqlite("k", "Default", "main"), "k");
        await AssertRegistersAsync<SqliteDialect>(connection, builder => builder.AddKeyedZenzeSqlite("k", (_, _) => new DatabaseTarget(connection)), "k");
    }

    /// <summary>
    /// SQL Server: by connection name, by function, and the keyed forms of both.
    /// </summary>
    [Fact]
    public async Task SqlServerRegistersInEveryForm()
    {
        const string connection = "Server=localhost;User ID=app;Password=app";
        await AssertRegistersAsync<SqlServerDialect>(connection, builder => builder.AddZenzeSqlServer());
        await AssertRegistersAsync<SqlServerDialect>(connection, builder => builder.AddZenzeSqlServer(_ => new DatabaseTarget(connection)));
        await AssertRegistersAsync<SqlServerDialect>(connection, builder => builder.AddKeyedZenzeSqlServer("k", "Default", "dbo"), "k");
        await AssertRegistersAsync<SqlServerDialect>(connection, builder => builder.AddKeyedZenzeSqlServer("k", (_, _) => new DatabaseTarget(connection)), "k");
        Assert.Throws<InvalidOperationException>(() => Host.CreateApplicationBuilder().AddZenzeSqlServer("Missing"));
    }
}
