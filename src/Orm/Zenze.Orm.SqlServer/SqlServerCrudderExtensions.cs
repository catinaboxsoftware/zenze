using System;
using System.Threading;
using System.Threading.Tasks;
using Zenze.Providers.SqlServer;
using Zenze.Queries.Mapping;

namespace Zenze.Orm.SqlServer;

/// <summary>
/// Writes of the crudder specific to SQL Server, on any ADO.NET driver
/// </summary>
public static class SqlServerCrudderExtensions
{
    /// <summary>
    /// Inserts an entity as <c>InsertAsync</c> does, with the identity key set on it instead of the one the database would generate (e.g. to copy rows between databases):
    /// the statement runs with <c>SET IDENTITY_INSERT</c> on for the table, which needs the permission to alter it
    /// </summary>
    /// <typeparam name="TSelf">The crudder</typeparam>
    /// <typeparam name="TTableMap">The map of the table</typeparam>
    /// <typeparam name="TEntity">The entity</typeparam>
    /// <param name="crudder">The crudder</param>
    /// <param name="entity">The entity, with its identity key set</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <returns>The number of rows inserted</returns>
    /// <exception cref="InvalidOperationException">Thrown when no column is set on the entity</exception>
    public static Task<int> InsertIdentityAsync<TSelf, TTableMap, TEntity>(this CrudderBase<TSelf, TTableMap, TEntity> crudder, TEntity entity, CancellationToken cancellationToken = default)
        where TSelf : CrudderBase<TSelf, TTableMap, TEntity>
        where TTableMap : TableMapBase, ITableMap<TTableMap>
        where TEntity : EntityBase<TEntity>, new()
    {
        ArgumentNullException.ThrowIfNull(crudder);
        return crudder.InsertAsync(entity, IdentityInsertModifier.Instance, cancellationToken, nameof(InsertIdentityAsync));
    }
}
