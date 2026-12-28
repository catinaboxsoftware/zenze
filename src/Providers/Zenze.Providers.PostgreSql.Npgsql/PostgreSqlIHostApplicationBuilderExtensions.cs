using System;
using System.Data.Common;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;
using Zenze.Queries.Sessions;

namespace Zenze.Providers.PostgreSql;

/// <summary>
/// Registers Zenze on PostgreSQL databases in an application, with the Npgsql driver: one database, the database chosen for each scope (e.g. the tenant of a request),
/// or more databases with a key; <c>AddZenzeOrm()</c> of Zenze.Orm, chained after them, adds the crudders. The data sources are kept for each connection string, logging through the logger factory of the application.
/// </summary>
public static class PostgreSqlIHostApplicationBuilderExtensions
{
    /// <summary>
    /// Provides the registration on a host application builder
    /// </summary>
    /// <param name="builder">The application builder</param>
    extension(IHostApplicationBuilder builder)
    {
        /// <summary>
        /// Registers the database of a connection string of the configuration: a QuerySession with the PostgreSQL dialect, a scoped service created in a scope the first time it is injected
        /// </summary>
        /// <param name="connectionName">The name of the connection string, in the ConnectionStrings section of the configuration</param>
        /// <param name="schema">The default schema of the tables, or null for the default one of the connection</param>
        /// <returns>The builder</returns>
        /// <exception cref="InvalidOperationException">Thrown when the connection string is missing or empty</exception>
        public IHostApplicationBuilder AddZenzePostgreSql(string connectionName = "Default", string? schema = null)
        {
            DatabaseTarget target = new(GetConnectionString(builder, connectionName), schema);
            builder.Services.AddZenze(PostgreSqlDialect.Instance, CreateDataSource, _ => target);
            return builder;
        }

        /// <summary>
        /// Registers the database chosen for each scope by a function, e.g. from the tenant of the request: a QuerySession with the PostgreSQL dialect, a scoped service created in a scope the first time it is injected
        /// </summary>
        /// <param name="resolveTarget">Resolves the connection string and the default schema of the scope, at most once for each scope when it succeeds</param>
        /// <returns>The builder</returns>
        public IHostApplicationBuilder AddZenzePostgreSql(Func<IServiceProvider, DatabaseTarget> resolveTarget)
        {
            builder.Services.AddZenze(PostgreSqlDialect.Instance, CreateDataSource, resolveTarget);
            return builder;
        }

        /// <summary>
        /// Registers with a key the database of a connection string of the configuration, to inject with <c>[FromKeyedServices(key)]</c>
        /// </summary>
        /// <param name="serviceKey">The key</param>
        /// <param name="connectionName">The name of the connection string, in the ConnectionStrings section of the configuration</param>
        /// <param name="schema">The default schema of the tables, or null for the default one of the connection</param>
        /// <returns>The builder</returns>
        /// <exception cref="InvalidOperationException">Thrown when the connection string is missing or empty</exception>
        public IHostApplicationBuilder AddKeyedZenzePostgreSql(object serviceKey, string connectionName, string? schema = null)
        {
            DatabaseTarget target = new(GetConnectionString(builder, connectionName), schema);
            builder.Services.AddKeyedZenze(serviceKey, PostgreSqlDialect.Instance, CreateDataSource, (_, _) => target);
            return builder;
        }

        /// <summary>
        /// Registers with a key the databases resolved by a function; with <see cref="KeyedService.AnyKey"/> every key is resolved at runtime,
        /// e.g. the key of a tenant to its server and schema
        /// </summary>
        /// <param name="serviceKey">The key, or <see cref="KeyedService.AnyKey"/> for every key</param>
        /// <param name="resolveTarget">Resolves the connection string and the default schema of a key, once for each key in each scope</param>
        /// <returns>The builder</returns>
        public IHostApplicationBuilder AddKeyedZenzePostgreSql(object serviceKey, Func<IServiceProvider, object?, DatabaseTarget> resolveTarget)
        {
            builder.Services.AddKeyedZenze(serviceKey, PostgreSqlDialect.Instance, CreateDataSource, resolveTarget);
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
    /// Creates the Npgsql data source of a connection string, logging through the logger factory of the application
    /// </summary>
    /// <param name="provider">The services of the application</param>
    /// <param name="connectionString">The connection string</param>
    /// <returns>The data source</returns>
    private static DbDataSource CreateDataSource(IServiceProvider provider, string connectionString) => new NpgsqlDataSourceBuilder(connectionString).UseLoggerFactory(provider.GetService<ILoggerFactory>()).Build();
}
