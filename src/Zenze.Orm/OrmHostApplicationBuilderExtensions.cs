using Microsoft.Extensions.Hosting;

namespace Zenze.Orm;

/// <summary>
/// Adds the crudders of Zenze.Orm to an application, after the registration of its databases (e.g. <c>builder.AddZenzeMySql("Shop").AddZenzeOrm()</c>)
/// </summary>
public static class OrmHostApplicationBuilderExtensions
{
    extension(IHostApplicationBuilder builder)
    {
        /// <summary>
        /// Registers the crudder factories on the databases of the application, as <see cref="OrmServiceCollectionExtensions"/> does on its services
        /// </summary>
        /// <returns>The builder</returns>
        public IHostApplicationBuilder AddZenzeOrm()
        {
            builder.Services.AddZenzeOrm();
            return builder;
        }
    }
}
