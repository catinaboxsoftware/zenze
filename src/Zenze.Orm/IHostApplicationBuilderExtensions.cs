using System;
using Microsoft.Extensions.Hosting;
using Zenze.Queries.Mapping;

namespace Zenze.Orm;

/// <summary>
/// Adds the crudders of Zenze.Orm to an application, after the registration of its databases (e.g. <c>builder.AddZenzeMySql("Shop").AddZenzeOrm()</c>)
/// </summary>
public static class IHostApplicationBuilderExtensions
{
    /// <summary>
    /// Provides the registration on a host application builder
    /// </summary>
    /// <param name="builder">The application builder</param>
    extension(IHostApplicationBuilder builder)
    {
        /// <summary>
        /// Registers the crudder factories on the databases of the application, as <see cref="IServiceCollectionExtensions"/> does on its services
        /// </summary>
        /// <param name="resolveSchema">Resolves schema references in the current service scope, or null for identity</param>
        /// <returns>The builder</returns>
        public IHostApplicationBuilder AddZenzeOrm(Func<IServiceProvider, SchemaResolutionContext, string>? resolveSchema = null)
        {
            builder.Services.AddZenzeOrm(resolveSchema);
            return builder;
        }
    }
}
