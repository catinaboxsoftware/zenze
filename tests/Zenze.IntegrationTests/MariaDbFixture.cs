using System;
using System.Threading.Tasks;
using Testcontainers.MariaDb;
using Xunit;

namespace Zenze.IntegrationTests;

/// <summary>
/// Starts a MariaDB server in Docker once for all the tests of the collection, for the behaviour MariaDB does not share with MySQL; with ZENZE_TEST_MARIADB set to a connection string it uses that server instead: the tests create and drop tables and databases, so use a server made for tests
/// </summary>
public sealed class MariaDbFixture : IAsyncLifetime
{
    /// <summary>
    /// Holds the MariaDB server container
    /// </summary>
    private readonly MariaDbContainer _container = new MariaDbBuilder("mariadb:12.3").Build();

    /// <summary>
    /// Gets the connection string
    /// </summary>
    public string ConnectionString => Environment.GetEnvironmentVariable("ZENZE_TEST_MARIADB") ?? _container.GetConnectionString();

    /// <summary>
    /// Starts the server.
    /// </summary>
    public Task InitializeAsync() => Environment.GetEnvironmentVariable("ZENZE_TEST_MARIADB") == null ? _container.StartAsync() : Task.CompletedTask;

    /// <summary>
    /// Stops and removes the server.
    /// </summary>
    public Task DisposeAsync() => _container.DisposeAsync().AsTask();
}
