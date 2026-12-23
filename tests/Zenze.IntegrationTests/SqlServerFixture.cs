using System;
using System.Threading.Tasks;
using Testcontainers.MsSql;
using Xunit;

namespace Zenze.IntegrationTests;

/// <summary>
/// Starts a SQL Server server in Docker once for all the tests of the collection; with ZENZE_TEST_SQLSERVER set to a connection string it uses that server instead: the tests create and drop tables and databases, so use a server made for tests (the image is only for x64: on a Mac with Apple silicon Docker Desktop needs the Apple Virtualization framework with Rosetta)
/// </summary>
public sealed class SqlServerFixture : IAsyncLifetime
{
    /// <summary>
    /// Holds the container of the server, of SQL Server 2025 or of the image in ZENZE_TEST_SQLSERVER_IMAGE, to try another version
    /// </summary>
    private readonly MsSqlContainer _container = new MsSqlBuilder(Environment.GetEnvironmentVariable("ZENZE_TEST_SQLSERVER_IMAGE") ?? "mcr.microsoft.com/mssql/server:2025-latest").Build();

    /// <summary>
    /// Gets the connection string
    /// </summary>
    public string ConnectionString => Environment.GetEnvironmentVariable("ZENZE_TEST_SQLSERVER") ?? _container.GetConnectionString();

    /// <summary>
    /// Starts the server.
    /// </summary>
    public Task InitializeAsync() => Environment.GetEnvironmentVariable("ZENZE_TEST_SQLSERVER") == null ? _container.StartAsync() : Task.CompletedTask;

    /// <summary>
    /// Stops and removes the server.
    /// </summary>
    public Task DisposeAsync() => _container.DisposeAsync().AsTask();
}
