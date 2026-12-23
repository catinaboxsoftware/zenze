using System;
using System.Threading.Tasks;
using Testcontainers.PostgreSql;
using Xunit;

namespace Zenze.IntegrationTests;

/// <summary>
/// Starts a PostgreSQL server in Docker once for all the tests of the collection; with ZENZE_TEST_POSTGRESQL set to a connection string it uses that server instead: the tests create and drop tables and databases, so use a server made for tests
/// </summary>
public sealed class PostgreSqlFixture : IAsyncLifetime
{
    /// <summary>
    /// Holds the PostgreSQL server container
    /// </summary>
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:18").Build();

    /// <summary>
    /// Gets the connection string
    /// </summary>
    public string ConnectionString => Environment.GetEnvironmentVariable("ZENZE_TEST_POSTGRESQL") ?? _container.GetConnectionString();

    /// <summary>
    /// Starts the server.
    /// </summary>
    public Task InitializeAsync() => Environment.GetEnvironmentVariable("ZENZE_TEST_POSTGRESQL") == null ? _container.StartAsync() : Task.CompletedTask;

    /// <summary>
    /// Stops and removes the server.
    /// </summary>
    public Task DisposeAsync() => _container.DisposeAsync().AsTask();
}
