using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Zenze.Queries.Sessions;

namespace Zenze.Migrations;

/// <summary>
/// Applies the migrations to the databases registered with Zenze (e.g. with <c>AddZenzeMySql</c> and <c>AddKeyedZenzeMySql</c>), each in its own scope,
/// with the session and the schema of its registration
/// </summary>
public static class IServiceProviderExtensions
{
    /// <summary>
    /// Provides the run of the migrations on a service provider
    /// </summary>
    /// <param name="services">The service provider</param>
    extension(IServiceProvider services)
    {
        /// <summary>
        /// Applies the migrations to the databases registered: the one without a key (a null key) and the ones with the given keys, e.g. the tenants of a registration
        /// with <c>KeyedService.AnyKey</c>, which the application lists; each database gets its own scope, so its session is used by the migrations alone
        /// </summary>
        /// <param name="options">The options of the migrations</param>
        /// <param name="keys">The keys of the databases, null for the database registered without a key; by default only the one without a key</param>
        /// <param name="cancellationToken">Cancels the operation</param>
        /// <returns>The number of scripts applied to each database, by name: the key as text, or <c>default</c> for the database without a key</returns>
        /// <exception cref="ArgumentException">Thrown when two keys give the same name</exception>
        /// <exception cref="InvalidOperationException">Thrown when a key is not registered</exception>
        /// <exception cref="MigrationException">Thrown when a database cannot be migrated: the databases before it stay migrated</exception>
        public async Task<IReadOnlyDictionary<string, int>> ApplyZenzeMigrationsAsync(MigrationOptions options, IEnumerable<object?>? keys = null, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(options);
            ILogger? logger = services.GetService<ILoggerFactory>()?.CreateLogger("Zenze.Migrations");
            MigrationRunner runner = new(options);
            Dictionary<string, int> applied = new(StringComparer.Ordinal);
            foreach (object? key in keys ?? [null])
            {
                //risolvo sessione e destinazione della registrazione in uno scope solo per questo database
                string name = key?.ToString() ?? "default";
                if (applied.ContainsKey(name)) throw new ArgumentException($"Two keys give the database name {name}", nameof(keys));
                await using AsyncServiceScope scope = services.CreateAsyncScope();
                QuerySession session = key == null ? scope.ServiceProvider.GetRequiredService<QuerySession>() : scope.ServiceProvider.GetRequiredKeyedService<QuerySession>(key);
                DatabaseTarget target = key == null ? scope.ServiceProvider.GetRequiredService<DatabaseTarget>() : scope.ServiceProvider.GetRequiredKeyedService<DatabaseTarget>(key);
                int count = await runner.ApplyAsync(new MigrationTarget(name, session) { Schema = target.Schema }, cancellationToken);
                applied.Add(name, count);
                logger?.LogInformation("Database {Name}: {Count} migration scripts applied", name, count);
            }
            return applied;
        }
    }
}
