using System;
using System.Collections.Generic;

namespace Zenze.Orm;

/// <summary>
/// Holds the entities that one read of a <see cref="CrudderBatch"/> returns, available after the batch is executed
/// </summary>
/// <typeparam name="TEntity">The entity read</typeparam>
public sealed class BatchRows<TEntity> where TEntity : class
{
    /// <summary>
    /// Holds the rows read by the batch, or null before it runs
    /// </summary>
    private List<TEntity>? _rows;

    /// <summary>
    /// Gets the entities read, in the order of the query
    /// </summary>
    /// <exception cref="InvalidOperationException">Thrown when the batch was not executed yet</exception>
    public IReadOnlyList<TEntity> Rows => _rows ?? throw new InvalidOperationException("The batch was not executed yet: await ExecuteAsync first");

    /// <summary>
    /// Sets the entities read
    /// </summary>
    /// <param name="rows">The entities</param>
    internal void SetRows(List<TEntity> rows) => _rows = rows;
}
