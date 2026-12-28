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
using Zenze.Queries.Dialects;
using Zenze.Queries.Sessions;
using Zenze.Tests.Support;

namespace Zenze.Tests;

/// <summary>
/// Protects the four ways of registering a database in each provider: by the name of a connection string or by a function, with or without a key;
/// each one gives a session with the dialect of its provider.
/// </summary>
public sealed class ProviderRegistrationTests
{
    /// <summary>
    /// Checks that the five dialects name five different databases, none of them Other (MariaDB is not MySQL), and the session repeats the one of its dialect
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
    private static async Task AssertRegistersAsync<TDialect>(string connectionString, Action<IHostApplicationBuilder> register, object? key = null) where TDialect : SqlDialectBase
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
    /// Checks the MySQL registration by connection name, by function, and the keyed forms of both.
    /// </summary>
    [Fact]
    public async Task MySqlRegistersInEveryForm()
    {
        const string CONNECTION = "Server=localhost;User ID=app";
        await AssertRegistersAsync<MySqlDialect>(CONNECTION, builder => builder.AddZenzeMySql());
        await AssertRegistersAsync<MySqlDialect>(CONNECTION, builder => builder.AddZenzeMySql(_ => new DatabaseTarget(CONNECTION)));
        await AssertRegistersAsync<MySqlDialect>(CONNECTION, builder => builder.AddKeyedZenzeMySql("k", "Default", "shop"), "k");
        await AssertRegistersAsync<MySqlDialect>(CONNECTION, builder => builder.AddKeyedZenzeMySql("k", (_, _) => new DatabaseTarget(CONNECTION)), "k");
    }

    /// <summary>
    /// Checks the MariaDB registration by connection name, by function, and the keyed forms of both.
    /// </summary>
    [Fact]
    public async Task MariaDbRegistersInEveryForm()
    {
        const string CONNECTION = "Server=localhost;User ID=app";
        await AssertRegistersAsync<MariaDbDialect>(CONNECTION, builder => builder.AddZenzeMariaDb());
        await AssertRegistersAsync<MariaDbDialect>(CONNECTION, builder => builder.AddZenzeMariaDb(_ => new DatabaseTarget(CONNECTION)));
        await AssertRegistersAsync<MariaDbDialect>(CONNECTION, builder => builder.AddKeyedZenzeMariaDb("k", "Default", "shop"), "k");
        await AssertRegistersAsync<MariaDbDialect>(CONNECTION, builder => builder.AddKeyedZenzeMariaDb("k", (_, _) => new DatabaseTarget(CONNECTION)), "k");
    }

    /// <summary>
    /// Checks the PostgreSQL registration by connection name, by function, and the keyed forms of both.
    /// </summary>
    [Fact]
    public async Task PostgreSqlRegistersInEveryForm()
    {
        const string CONNECTION = "Host=localhost;Username=app;Password=app";
        await AssertRegistersAsync<PostgreSqlDialect>(CONNECTION, builder => builder.AddZenzePostgreSql());
        await AssertRegistersAsync<PostgreSqlDialect>(CONNECTION, builder => builder.AddZenzePostgreSql(_ => new DatabaseTarget(CONNECTION)));
        await AssertRegistersAsync<PostgreSqlDialect>(CONNECTION, builder => builder.AddKeyedZenzePostgreSql("k", "Default", "shop"), "k");
        await AssertRegistersAsync<PostgreSqlDialect>(CONNECTION, builder => builder.AddKeyedZenzePostgreSql("k", (_, _) => new DatabaseTarget(CONNECTION)), "k");
    }

    /// <summary>
    /// Checks the SQLite registration by connection name, by function, and the keyed forms of both.
    /// </summary>
    [Fact]
    public async Task SqliteRegistersInEveryForm()
    {
        const string CONNECTION = "Data Source=:memory:";
        await AssertRegistersAsync<SqliteDialect>(CONNECTION, builder => builder.AddZenzeSqlite());
        await AssertRegistersAsync<SqliteDialect>(CONNECTION, builder => builder.AddZenzeSqlite(_ => new DatabaseTarget(CONNECTION)));
        await AssertRegistersAsync<SqliteDialect>(CONNECTION, builder => builder.AddKeyedZenzeSqlite("k", "Default", "main"), "k");
        await AssertRegistersAsync<SqliteDialect>(CONNECTION, builder => builder.AddKeyedZenzeSqlite("k", (_, _) => new DatabaseTarget(CONNECTION)), "k");
    }

    /// <summary>
    /// Checks the SQL Server registration by connection name, by function, and the keyed forms of both.
    /// </summary>
    [Fact]
    public async Task SqlServerRegistersInEveryForm()
    {
        const string CONNECTION = "Server=localhost;User ID=app;Password=app";
        await AssertRegistersAsync<SqlServerDialect>(CONNECTION, builder => builder.AddZenzeSqlServer());
        await AssertRegistersAsync<SqlServerDialect>(CONNECTION, builder => builder.AddZenzeSqlServer(_ => new DatabaseTarget(CONNECTION)));
        await AssertRegistersAsync<SqlServerDialect>(CONNECTION, builder => builder.AddKeyedZenzeSqlServer("k", "Default", "dbo"), "k");
        await AssertRegistersAsync<SqlServerDialect>(CONNECTION, builder => builder.AddKeyedZenzeSqlServer("k", (_, _) => new DatabaseTarget(CONNECTION)), "k");
        Assert.Throws<InvalidOperationException>(() => Host.CreateApplicationBuilder().AddZenzeSqlServer("Missing"));
    }
}
