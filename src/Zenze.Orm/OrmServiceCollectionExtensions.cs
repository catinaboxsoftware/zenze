using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Zenze.Queries;

namespace Zenze.Orm;

/// <summary>
/// Adds the crudders of Zenze.Orm to the databases registered by the database packages (e.g. <c>AddZenzeMySql</c>): a <see cref="CrudderFactory"/> as a scoped service,
/// on the <see cref="QuerySession"/> of the registration, with the default schema of its <see cref="DatabaseTarget"/> and every <see cref="ICrudderHook"/> registered
/// </summary>
public static class OrmServiceCollectionExtensions
{
    extension(IServiceCollection services)
    {
        /// <summary>
        /// Registers <see cref="CrudderFactory"/> as a scoped service: in a scope it is created the first time it is injected, on the session of the database
        /// registered without a key; injected with <c>[FromKeyedServices(key)]</c> it is created for that key (with <see cref="KeyedService.AnyKey"/>), on the session of the key.
        /// It needs the database registered without a key, or with that key, when it is injected. Calling it more times registers it once; a factory registered before by the application is kept.
        /// </summary>
        /// <returns>The services</returns>
        public IServiceCollection AddZenzeOrm()
        {
            services.TryAddScoped(provider => new CrudderFactory(provider.GetRequiredService<QuerySession>(), [.. provider.GetServices<ICrudderHook>()], provider.GetRequiredService<DatabaseTarget>().Schema));
            services.TryAddKeyedScoped(KeyedService.AnyKey, (provider, key) => new CrudderFactory(provider.GetRequiredKeyedService<QuerySession>(key), [.. provider.GetServices<ICrudderHook>()], provider.GetRequiredKeyedService<DatabaseTarget>(key).Schema));
            return services;
        }
    }
}
