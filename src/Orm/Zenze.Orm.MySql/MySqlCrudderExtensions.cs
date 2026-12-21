using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Zenze.Queries;
using Zenze.Queries.Mapping;
using Zenze.Queries.Predicates;

namespace Zenze.Orm.MySql;

/// <summary>
/// Writes of the crudder specific to MySQL and MariaDB. MariaDB does not count the rows an IGNORE update skips, so the update ones throw <see cref="NotSupportedException"/> there; the delete ones work on both
/// </summary>
public static class MySqlCrudderExtensions
{
    /// <summary>
    /// Updates the row of an entity as <c>UpdateAsync</c> does, skipping the row the database refuses (IGNORE)
    /// </summary>
    /// <returns>The number of rows updated, without the skipped ones</returns>
    public static Task<int> UpdateIgnoreAsync<TSelf, TTableMap, TEntity>(this CrudderBase<TSelf, TTableMap, TEntity> crudder, TEntity entity, CancellationToken cancellationToken = default)
    where TSelf : CrudderBase<TSelf, TTableMap, TEntity>
    where TTableMap : TableMapBase, ITableMap<TTableMap>
    where TEntity : EntityBase<TEntity>, new()
        => crudder.UpdateAsync(entity, IgnoreModifier.Instance, cancellationToken, nameof(UpdateIgnoreAsync));

    /// <summary>
    /// Updates more entities as <c>UpdateManyAsync</c> does, skipping the rows the database refuses (IGNORE)
    /// </summary>
    /// <returns>The number of rows updated, without the skipped ones</returns>
    public static Task<int> UpdateManyIgnoreAsync<TSelf, TTableMap, TEntity>(this CrudderBase<TSelf, TTableMap, TEntity> crudder, IEnumerable<TEntity> entities, CancellationToken cancellationToken = default)
    where TSelf : CrudderBase<TSelf, TTableMap, TEntity>
    where TTableMap : TableMapBase, ITableMap<TTableMap>
    where TEntity : EntityBase<TEntity>, new()
        => crudder.UpdateManyAsync(entities, IgnoreModifier.Instance, cancellationToken, nameof(UpdateManyIgnoreAsync));

    /// <summary>
    /// Deletes the row of an entity as <c>DeleteAsync</c> does, skipping it if the database refuses (IGNORE)
    /// </summary>
    /// <returns>The number of rows deleted</returns>
    public static Task<int> DeleteIgnoreAsync<TSelf, TTableMap, TEntity>(this CrudderBase<TSelf, TTableMap, TEntity> crudder, TEntity entity, CancellationToken cancellationToken = default)
    where TSelf : CrudderBase<TSelf, TTableMap, TEntity>
    where TTableMap : TableMapBase, ITableMap<TTableMap>
    where TEntity : EntityBase<TEntity>, new()
        => crudder.DeleteAsync(entity, IgnoreModifier.Instance, cancellationToken, nameof(DeleteIgnoreAsync));

    /// <summary>
    /// Deletes more entities as <c>DeleteManyAsync</c> does, skipping the rows the database refuses (IGNORE)
    /// </summary>
    /// <returns>The number of rows deleted</returns>
    public static Task<int> DeleteManyIgnoreAsync<TSelf, TTableMap, TEntity>(this CrudderBase<TSelf, TTableMap, TEntity> crudder, IEnumerable<TEntity> entities, CancellationToken cancellationToken = default)
    where TSelf : CrudderBase<TSelf, TTableMap, TEntity>
    where TTableMap : TableMapBase, ITableMap<TTableMap>
    where TEntity : EntityBase<TEntity>, new()
        => crudder.DeleteManyAsync(entities, IgnoreModifier.Instance, cancellationToken, nameof(DeleteManyIgnoreAsync));

    /// <summary>
    /// Deletes the rows that match a condition as <c>DeleteWhereAsync</c> does, skipping the rows the database refuses (IGNORE)
    /// </summary>
    /// <returns>The number of rows deleted</returns>
    public static Task<int> DeleteWhereIgnoreAsync<TSelf, TTableMap, TEntity>(this CrudderBase<TSelf, TTableMap, TEntity> crudder, PredicateCollection where, CancellationToken cancellationToken = default)
    where TSelf : CrudderBase<TSelf, TTableMap, TEntity>
    where TTableMap : TableMapBase, ITableMap<TTableMap>
    where TEntity : EntityBase<TEntity>, new()
        => crudder.DeleteWhereAsync(where, IgnoreModifier.Instance, cancellationToken, nameof(DeleteWhereIgnoreAsync));

    /// <summary>
    /// Deletes all the rows as <c>DeleteAllAsync</c> does, skipping the rows the database refuses (IGNORE)
    /// </summary>
    /// <returns>The number of rows deleted</returns>
    public static Task<int> DeleteAllIgnoreAsync<TSelf, TTableMap, TEntity>(this CrudderBase<TSelf, TTableMap, TEntity> crudder, CancellationToken cancellationToken = default)
    where TSelf : CrudderBase<TSelf, TTableMap, TEntity>
    where TTableMap : TableMapBase, ITableMap<TTableMap>
    where TEntity : EntityBase<TEntity>, new()
        => crudder.DeleteAllAsync(IgnoreModifier.Instance, cancellationToken, nameof(DeleteAllIgnoreAsync));
}
