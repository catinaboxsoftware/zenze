using System;
using System.Data.Common;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Zenze.Queries.Sessions;

namespace Zenze.Providers.Sqlite;

/// <summary>
/// Registers Zenze on SQLite databases in an application, with the Microsoft.Data.Sqlite driver: one database, the database chosen for each scope (e.g. the file of a tenant),
/// or more databases with a key; <c>AddZenzeOrm()</c> of Zenze.Orm, chained after them, adds the crudders. The data sources are kept for each connection string (e.g. <c>Data Source=app.db</c>).
/// </summary>
public static class SqliteIHostApplicationBuilderExtensions
{
    /// <summary>
    /// Provides the registration on a host application builder
    /// </summary>
    /// <param name="builder">The application builder</param>
    extension(IHostApplicationBuilder builder)
    {
        /// <summary>
        /// Registers the database of a connection string of the configuration: a QuerySession with the SQLite dialect, a scoped service created in a scope the first time it is injected
        /// </summary>
        /// <param name="connectionName">The name of the connection string, in the ConnectionStrings section of the configuration</param>
        /// <param name="schema">The attached database of the tables (e.g. <c>main</c>), or null to look each table up in the databases of the connection (temp, main, then the attached ones)</param>
        /// <returns>The builder</returns>
        /// <exception cref="InvalidOperationException">Thrown when the connection string is missing or empty</exception>
        public IHostApplicationBuilder AddZenzeSqlite(string connectionName = "Default", string? schema = null)
        {
            DatabaseTarget target = new(GetConnectionString(builder, connectionName), schema);
            builder.Services.AddZenze(SqliteDialect.Instance, CreateDataSource, _ => target);
            return builder;
        }

        /// <summary>
        /// Registers the database chosen for each scope by a function, e.g. from the tenant of the request: a QuerySession with the SQLite dialect, a scoped service created in a scope the first time it is injected
        /// </summary>
        /// <param name="resolveTarget">Resolves the connection string and the attached database of the scope, at most once for each scope when it succeeds</param>
        /// <returns>The builder</returns>
        public IHostApplicationBuilder AddZenzeSqlite(Func<IServiceProvider, DatabaseTarget> resolveTarget)
        {
            builder.Services.AddZenze(SqliteDialect.Instance, CreateDataSource, resolveTarget);
            return builder;
        }

        /// <summary>
        /// Registers with a key the database of a connection string of the configuration, to inject with <c>[FromKeyedServices(key)]</c>
        /// </summary>
        /// <param name="serviceKey">The key</param>
        /// <param name="connectionName">The name of the connection string, in the ConnectionStrings section of the configuration</param>
        /// <param name="schema">The attached database of the tables (e.g. <c>main</c>), or null to look each table up in the databases of the connection (temp, main, then the attached ones)</param>
        /// <returns>The builder</returns>
        /// <exception cref="InvalidOperationException">Thrown when the connection string is missing or empty</exception>
        public IHostApplicationBuilder AddKeyedZenzeSqlite(object serviceKey, string connectionName, string? schema = null)
        {
            DatabaseTarget target = new(GetConnectionString(builder, connectionName), schema);
            builder.Services.AddKeyedZenze(serviceKey, SqliteDialect.Instance, CreateDataSource, (_, _) => target);
            return builder;
        }

        /// <summary>
        /// Registers with a key the databases resolved by a function; with <see cref="KeyedService.AnyKey"/> every key is resolved at runtime,
        /// e.g. the key of a tenant to its database file
        /// </summary>
        /// <param name="serviceKey">The key, or <see cref="KeyedService.AnyKey"/> for every key</param>
        /// <param name="resolveTarget">Resolves the connection string and the attached database of a key, once for each key in each scope</param>
        /// <returns>The builder</returns>
        public IHostApplicationBuilder AddKeyedZenzeSqlite(object serviceKey, Func<IServiceProvider, object?, DatabaseTarget> resolveTarget)
        {
            builder.Services.AddKeyedZenze(serviceKey, SqliteDialect.Instance, CreateDataSource, resolveTarget);
            return builder;
        }
    }

    /// <summary>
    /// Gets a connection string of the configuration
    /// </summary>
    /// <param name="builder">The builder of the application</param>
    /// <param name="connectionName">The name of the connection string</param>
    /// <returns>The connection string</returns>
    /// <exception cref="InvalidOperationException">Thrown when the connection string is missing or empty</exception>
    private static string GetConnectionString(IHostApplicationBuilder builder, string connectionName)
    {
        string? connectionString = builder.Configuration.GetConnectionString(connectionName);
        if (String.IsNullOrWhiteSpace(connectionString)) throw new InvalidOperationException($"The connection string {connectionName} is missing from the ConnectionStrings section of the configuration");
        return connectionString;
    }

    /// <summary>
    /// Creates the data source of a connection string, from which each session opens its Microsoft.Data.Sqlite connection, kept until the session ends
    /// </summary>
    /// <param name="provider">The services of the application</param>
    /// <param name="connectionString">The connection string</param>
    /// <returns>The data source</returns>
    private static DbDataSource CreateDataSource(IServiceProvider provider, string connectionString) => SqliteFactory.Instance.CreateDataSource(connectionString);
}
