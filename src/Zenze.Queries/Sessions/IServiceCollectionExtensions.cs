using System;
using System.Data.Common;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Zenze.Queries.Dialects;
using Zenze.Queries.Mapping;

namespace Zenze.Queries.Sessions;

/// <summary>
/// Registers Zenze in the services of an application; the database packages (Zenze.Providers.MySql, Zenze.Providers.MariaDb, Zenze.Providers.PostgreSql, Zenze.Providers.Sqlite) call it with their driver and dialect.
/// It registers the sessions of the query builder; <c>AddZenzeOrm</c> of Zenze.Orm adds the crudder factories on them.
/// The data sources are kept for each dialect and connection string (<see cref="ZenzeDataSources"/>), the sessions for each dialect and connection string in a scope (<see cref="ZenzeSessions"/>).
/// </summary>
public static class IServiceCollectionExtensions
{
    /// <summary>
    /// Provides the registration on a service collection
    /// </summary>
    /// <param name="services">The service collection</param>
    extension(IServiceCollection services)
    {
        /// <summary>
        /// Registers scoped table map factories for the default database and keyed databases
        /// </summary>
        /// <param name="resolveSchema">Resolves schema requests with the current services, or null for identity</param>
        /// <returns>The services</returns>
        public IServiceCollection AddZenzeTableMaps(Func<IServiceProvider, SchemaResolutionContext, string>? resolveSchema = null)
        {
            services.TryAddScoped(provider => new TableMapFactory(provider.GetRequiredService<QuerySession>(), provider.GetRequiredService<DatabaseTarget>().Schema, resolveSchema == null ? null : context => resolveSchema(provider, context)));
            services.TryAddKeyedScoped(KeyedService.AnyKey, (provider, key) => new TableMapFactory(provider.GetRequiredKeyedService<QuerySession>(key), provider.GetRequiredKeyedService<DatabaseTarget>(key).Schema, resolveSchema == null ? null : context => resolveSchema(provider, context)));
            return services;
        }

        /// <summary>
        /// Registers the <see cref="DatabaseTarget"/> resolved by the function and its <see cref="QuerySession"/> as scoped services: in a scope (e.g. a request)
        /// they are created the first time they are injected, and the same instances serve the rest of the scope. The function runs at most once for each scope when it succeeds,
        /// when the target or the session is first needed: it can choose the database of the scope, e.g. the tenant of the request.
        /// </summary>
        /// <param name="dialect">The dialect of the database</param>
        /// <param name="createDataSource">Creates the data source of the driver for a connection string, once for each dialect and connection string</param>
        /// <param name="resolveTarget">Resolves the connection string and the default schema of the scope</param>
        /// <returns>The services</returns>
        public IServiceCollection AddZenze(SqlDialectBase dialect, Func<IServiceProvider, string, DbDataSource> createDataSource, Func<IServiceProvider, DatabaseTarget> resolveTarget)
        {
            services.TryAddSingleton<ZenzeDataSources>();
            services.TryAddScoped<ZenzeSessions>();
            services.AddScoped(resolveTarget);
            services.AddScoped(provider => provider.GetRequiredService<ZenzeSessions>().GetSession(dialect, provider.GetRequiredService<DatabaseTarget>().ConnectionString, connectionString => createDataSource(provider, connectionString)));
            return services;
        }

        /// <summary>
        /// Registers with a key the <see cref="DatabaseTarget"/> resolved by the function and its <see cref="QuerySession"/> as scoped services, to inject with <c>[FromKeyedServices(key)]</c>:
        /// in a scope they are created the first time the key is injected.
        /// With <see cref="KeyedService.AnyKey"/> every key is resolved by the function, e.g. the database of a tenant chosen at runtime.
        /// The keys on the same connection string share the session of the scope.
        /// </summary>
        /// <param name="serviceKey">The key, or <see cref="KeyedService.AnyKey"/> for every key</param>
        /// <param name="dialect">The dialect of the database</param>
        /// <param name="createDataSource">Creates the data source of the driver for a connection string, once for each dialect and connection string</param>
        /// <param name="resolveTarget">Resolves the connection string and the default schema of a key</param>
        /// <returns>The services</returns>
        public IServiceCollection AddKeyedZenze(object serviceKey, SqlDialectBase dialect, Func<IServiceProvider, string, DbDataSource> createDataSource, Func<IServiceProvider, object?, DatabaseTarget> resolveTarget)
        {
            services.TryAddSingleton<ZenzeDataSources>();
            services.TryAddScoped<ZenzeSessions>();
            services.AddKeyedScoped(serviceKey, resolveTarget);
            services.AddKeyedScoped(serviceKey, (provider, key) => provider.GetRequiredService<ZenzeSessions>().GetSession(dialect, provider.GetRequiredKeyedService<DatabaseTarget>(key).ConnectionString, connectionString => createDataSource(provider, connectionString)));
            return services;
        }
    }
}
