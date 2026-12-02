using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Zenze.Providers.Sqlite;
using Zenze.Queries.Mapping;

namespace Zenze.Orm.Sqlite;

/// <summary>
/// Writes of the crudder specific to SQLite, which has no DELETE that skips the refused rows
/// </summary>
public static class SqliteCrudderExtensions
{
    /// <summary>
    /// Updates the row of an entity as <c>UpdateAsync</c> does, skipping the row the database refuses (OR IGNORE)
    /// </summary>
    /// <returns>The number of rows updated, without the skipped ones</returns>
    public static Task<int> UpdateIgnoreAsync<TSelf, TTableMap, TEntity>(this CrudderBase<TSelf, TTableMap, TEntity> crudder, TEntity entity, CancellationToken cancellationToken = default, [CallerMemberName] string caller = "")
    where TSelf : CrudderBase<TSelf, TTableMap, TEntity>
    where TTableMap : ITableMap<TTableMap>
    where TEntity : class, IEntity<TEntity>
        => crudder.UpdateAsync(entity, SqliteIgnore.Instance, cancellationToken, caller);

    /// <summary>
    /// Updates more entities as <c>UpdateManyAsync</c> does, skipping the rows the database refuses (OR IGNORE)
    /// </summary>
    /// <returns>The number of rows updated, without the skipped ones</returns>
    public static Task<int> UpdateManyIgnoreAsync<TSelf, TTableMap, TEntity>(this CrudderBase<TSelf, TTableMap, TEntity> crudder, IEnumerable<TEntity> entities, CancellationToken cancellationToken = default, [CallerMemberName] string caller = "")
    where TSelf : CrudderBase<TSelf, TTableMap, TEntity>
    where TTableMap : ITableMap<TTableMap>
    where TEntity : class, IEntity<TEntity>
        => crudder.UpdateManyAsync(entities, SqliteIgnore.Instance, cancellationToken, caller);
}
