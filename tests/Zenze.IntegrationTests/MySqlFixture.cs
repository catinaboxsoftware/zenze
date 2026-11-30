using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using MySqlConnector;
using Testcontainers.MySql;
using Xunit;
using Zenze.Providers.MySql;
using Zenze.Queries;

namespace Zenze.IntegrationTests;

/// <summary>
/// Starts a MySQL server in Docker once for all the tests of the collection, with a small schema and data set; with ZENZE_TEST_MYSQL set to a connection string it uses that server instead: the tests create and drop tables and databases, so use a server made for tests
/// </summary>
public sealed class MySqlFixture : IAsyncLifetime
{
    /// <summary>
    /// The MySQL server container
    /// </summary>
    private readonly MySqlContainer _container = new MySqlBuilder("mysql:9.7").Build();

    /// <summary>
    /// Gets the connection string; IgnorePrepare=false makes Prepare() use real server-side prepared statements
    /// </summary>
    public string ConnectionString => new MySqlConnectionStringBuilder(Environment.GetEnvironmentVariable("ZENZE_TEST_MYSQL") ?? _container.GetConnectionString()) { IgnorePrepare = false }.ConnectionString;

    /// <summary>
    /// Starts the server and creates the schema and the data used by the tests.
    /// </summary>
    public async Task InitializeAsync()
    {
        if (Environment.GetEnvironmentVariable("ZENZE_TEST_MYSQL") == null)
        {
            await _container.StartAsync();
        }
        await ExecuteAsync("""
            CREATE TABLE users (
                id INT PRIMARY KEY,
                email VARCHAR(100) NOT NULL,
                country CHAR(2) NOT NULL,
                nickname VARCHAR(50) NULL,
                data JSON NULL,
                KEY idx_email (email),
                KEY idx_country (country)
            );
            CREATE TABLE orders (
                id INT PRIMARY KEY,
                user_id INT NOT NULL,
                status VARCHAR(10) NOT NULL,
                price DECIMAL(10, 2) NOT NULL,
                qty INT NOT NULL,
                total DECIMAL(10, 2) NOT NULL,
                created_at DATETIME NOT NULL,
                KEY idx_user (user_id),
                KEY idx_status (status)
            );
            CREATE TABLE calendar (day DATE PRIMARY KEY);
            CREATE TABLE banned (user_id INT PRIMARY KEY);
            INSERT INTO users VALUES
                (1, 'anna@x.it', 'IT', 'anna', '{"city": "Roma"}'),
                (2, 'bruno@x.it', 'IT', NULL, '{"city": "Milano"}'),
                (3, 'claire@x.fr', 'FR', 'claire', NULL);
            INSERT INTO orders VALUES
                (1, 1, 'paid', 10.00, 2, 20.00, '2026-01-10 10:00:00'),
                (2, 1, 'sent', 5.00, 1, 5.00, '2026-02-10 10:00:00'),
                (3, 2, 'paid', 100.00, 3, 300.00, '2026-01-15 10:00:00'),
                (4, 3, 'paid', 50.00, 1, 50.00, '2026-03-01 10:00:00'),
                (5, 3, 'refunded', 7.50, 2, 15.00, '2026-03-05 10:00:00');
            INSERT INTO calendar VALUES ('2026-01-01'), ('2026-01-02'), ('2026-01-03');
            INSERT INTO banned VALUES (3);
            """);
    }

    /// <summary>
    /// Stops and removes the server container.
    /// </summary>
    public Task DisposeAsync() => _container.DisposeAsync().AsTask();

    /// <summary>
    /// Runs SQL without results
    /// </summary>
    public async Task ExecuteAsync(string sql)
    {
        await using var connection = new MySqlConnection(ConnectionString);
        await connection.OpenAsync();
        await using var command = new MySqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    /// <summary>
    /// Builds a query with the MySQL dialect and returns its rows; with <paramref name="prepare"/> the statement is prepared on the server,
    /// so parameters are not substituted in the text by the client
    /// </summary>
    public async Task<List<object?[]>> GetRowsAsync(IQuery query, bool prepare = false, MySqlConnection? connection = null, MySqlTransaction? transaction = null)
    {
        var (sql, parameters) = query.GetQuery(MySqlDialect.Instance);
        var owned = connection == null;
        connection ??= new MySqlConnection(ConnectionString);
        try
        {
            if (owned) await connection.OpenAsync();
            await using var command = new MySqlCommand(sql, connection, transaction);
            foreach (var (name, value) in parameters)
            {
                command.Parameters.AddWithValue(name, value ?? DBNull.Value);
            }
            if (prepare) await command.PrepareAsync();
            await using var reader = await command.ExecuteReaderAsync();
            var rows = new List<object?[]>();
            while (await reader.ReadAsync())
            {
                var row = new object?[reader.FieldCount];
                for (int i = 0; i < row.Length; i++)
                {
                    row[i] = reader.IsDBNull(i) ? null : reader.GetValue(i);
                }
                rows.Add(row);
            }
            return rows;
        }
        finally
        {
            if (owned) await connection.DisposeAsync();
        }
    }

    /// <summary>
    /// Returns the single value of a query
    /// </summary>
    public async Task<long> GetCountAsync(IQuery query) => Convert.ToInt64((await GetRowsAsync(query))[0][0]);
}
