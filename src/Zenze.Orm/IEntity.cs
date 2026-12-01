using Zenze.Queries.Mapping;

namespace Zenze.Orm;

/// <summary>
/// Defines common entity copying, hydration and change tracking operations
/// </summary>
/// <typeparam name="TSelf">The concrete entity type</typeparam>
public interface IEntity<TSelf> where TSelf : class, IEntity<TSelf>
{
    /// <summary>
    /// Copies mapped values through the destination setters, preserving primary keys unless explicitly included
    /// </summary>
    /// <param name="entity">The destination entity</param>
    /// <param name="includePrimaryKey">Whether to copy every primary key component; false preserves the destination keys</param>
    void CopyTo(TSelf entity, bool includePrimaryKey = false);

    /// <summary>
    /// Creates a shallow copy with new-entity tracking and optionally includes primary keys
    /// </summary>
    /// <param name="includePrimaryKey">Whether to copy primary keys; false retains the new instance keys</param>
    /// <returns>A distinct entity without the source persistence state or original values</returns>
    TSelf Clone(bool includePrimaryKey = false);

    /// <summary>
    /// Copies stored values and clears pending changes, or accepts the current values when the source is this entity
    /// </summary>
    /// <param name="entity">The entity containing the stored values</param>
    void Hydrate(TSelf entity);

    /// <summary>
    /// Accepts the current values as stored, clears pending changes and forgets recorded original values
    /// </summary>
    void ClearChangedColumns();

    /// <summary>
    /// Marks all mapped columns as changed without discarding persistence state or recorded original values
    /// </summary>
    void MarkAllColumnsChanged();

    /// <summary>
    /// Gets whether a mapped column was set since creation or the last acceptance of stored values
    /// </summary>
    /// <param name="column">The mapped column, whose schema and alias do not affect its position</param>
    /// <returns>True when the column has pending changes</returns>
    bool IsColumnChanged(IColumnMap column);

    /// <summary>
    /// Sets one column's pending-change flag without assigning its value
    /// </summary>
    /// <param name="column">The mapped column</param>
    /// <param name="isChanged">True to mark it without inventing an original value; false to clear its flag and recorded original value</param>
    void SetColumnChange(IColumnMap column, bool isChanged);

    /// <summary>
    /// Gets the mapped column value before its first change after hydration or persistence
    /// </summary>
    /// <param name="column">The mapped column</param>
    /// <returns>The recorded value, or null when no original value was recorded</returns>
    object? GetOriginalValue(IColumnMap column);
}
