using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;

namespace Zenze.Migrations;

/// <summary>
/// Applies the migrations when an application starts, before it serves requests (e.g. <c>await app.ApplyZenzeMigrationsAsync(options)</c> before <c>app.Run()</c>)
/// </summary>
public static class IHostExtensions
{
    /// <summary>
    /// Provides the run of the migrations on a host
    /// </summary>
    /// <param name="host">The host</param>
    extension(IHost host)
    {
        /// <summary>
        /// Applies the migrations to the databases registered in the application, as <see cref="IServiceProviderExtensions"/> does on its services;
        /// an error stops here, so the application does not start on a database not migrated
        /// </summary>
        /// <param name="options">The options of the migrations</param>
        /// <param name="keys">The keys of the databases, null for the database registered without a key; by default only the one without a key</param>
        /// <param name="cancellationToken">Cancels the operation</param>
        /// <returns>The number of scripts applied to each database, by name</returns>
        /// <exception cref="MigrationException">Thrown when a database cannot be migrated</exception>
        public Task<IReadOnlyDictionary<string, int>> ApplyZenzeMigrationsAsync(MigrationOptions options, IEnumerable<object?>? keys = null, CancellationToken cancellationToken = default) => host.Services.ApplyZenzeMigrationsAsync(options, keys, cancellationToken);
    }
}
