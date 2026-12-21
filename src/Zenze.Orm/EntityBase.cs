using System;
using System.Collections.Generic;
using Zenze.Queries.Mapping;

namespace Zenze.Orm;

/// <summary>
/// Base class of the entities, generated or written by hand: it implements entity copying, hydration and entity-owned bitmap change tracking.
/// It is a class and not an interface, so that a member added later reaches every entity without changing it; the new members are protected or explicit, never public, since an entity has a public property for each column
/// </summary>
/// <typeparam name="TSelf">The concrete entity type with a public parameterless constructor</typeparam>
public abstract class EntityBase<TSelf> : IEntityState where TSelf : EntityBase<TSelf>, new()
{
    /// <summary>
    /// Holds the physical table name independently of schema and alias
    /// </summary>
    private readonly string _tableName;

    /// <summary>
    /// Maps physical column names to contiguous entity-owned positions
    /// </summary>
    private readonly IReadOnlyDictionary<string, int> _columnOrdinals;

    /// <summary>
    /// Tracks the first sixty-four columns without an array allocation
    /// </summary>
    private ulong _changedColumns;

    /// <summary>
    /// Tracks additional columns when they are first set
    /// </summary>
    private ulong[]? _additionalChangedColumns;

    /// <summary>
    /// Holds original values recorded on the first change after persistence
    /// </summary>
    private object?[]? _originalValues;

    /// <summary>
    /// Records whether original values should be retained after hydration or persistence
    /// </summary>
    private bool _isStored;

    /// <summary>
    /// Creates the entity tracker using the concrete entity's immutable column metadata
    /// </summary>
    /// <param name="tableName">The physical table name</param>
    /// <param name="columnOrdinals">The shared column names and contiguous positions, including generated columns</param>
    protected EntityBase(string tableName, IReadOnlyDictionary<string, int> columnOrdinals)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tableName);
        ArgumentNullException.ThrowIfNull(columnOrdinals);
        _tableName = tableName;
        _columnOrdinals = columnOrdinals;
    }

    /// <summary>
    /// Copies mapped values through the destination setters, preserving primary keys unless explicitly included
    /// </summary>
    /// <param name="entity">The destination entity</param>
    /// <remarks>Reference values remain shared, and pending original values on the destination are retained</remarks>
    /// <param name="includePrimaryKey">Whether to copy every primary key component; false preserves the destination keys</param>
    public abstract void CopyTo(TSelf entity, bool includePrimaryKey = false);

    /// <summary>
    /// Creates a shallow copy with fresh new-entity tracking and optionally includes primary keys
    /// </summary>
    /// <param name="includePrimaryKey">Whether to copy primary keys; false retains the new instance keys</param>
    /// <returns>A distinct entity without the source persistence state or original values</returns>
    public TSelf Clone(bool includePrimaryKey = false)
    {
        TSelf entity = new();
        CopyTo(entity, includePrimaryKey);
        return entity;
    }

    /// <summary>
    /// Copies stored values and clears pending changes, or accepts the current values when the source is this entity
    /// </summary>
    /// <param name="entity">The entity containing the stored values</param>
    public void Hydrate(TSelf entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        if (!ReferenceEquals(entity, this))
        {
            entity.CopyTo((TSelf)this, includePrimaryKey: true);
        }
        ClearChangedColumns();
    }

    /// <summary>
    /// Accepts the current values as stored, clears pending changes and forgets recorded original values
    /// </summary>
    public void ClearChangedColumns()
    {
        _changedColumns = 0;
        if (_additionalChangedColumns != null)
        {
            Array.Clear(_additionalChangedColumns);
        }
        _originalValues = null;
        _isStored = true;
    }

    /// <inheritdoc />
    bool IEntityState.IsStored => _isStored;

    /// <inheritdoc />
    Action IEntityState.CreateRestore()
    {
        TSelf values = Clone(includePrimaryKey: true);
        ulong changedColumns = _changedColumns;
        ulong[]? additionalChangedColumns = _additionalChangedColumns?.AsSpan().ToArray();
        object?[]? originalValues = _originalValues?.AsSpan().ToArray();
        bool isStored = _isStored;
        return () =>
        {
            //rimetto i valori e poi il tracciamento, che la copia dei valori avrebbe cambiato
            values.CopyTo((TSelf)this, includePrimaryKey: true);
            _changedColumns = changedColumns;
            _additionalChangedColumns = additionalChangedColumns;
            _originalValues = originalValues;
            _isStored = isStored;
        };
    }

    /// <summary>
    /// Gets whether the mapped column was set since creation or the last hydration or write
    /// </summary>
    /// <param name="column">The mapped column, whose schema and alias do not affect its position</param>
    /// <returns>True when the column has pending changes</returns>
    public bool IsColumnChanged(ColumnMap column) => IsColumnChanged(GetColumnOrdinal(column));

    /// <summary>
    /// Sets one column's pending-change flag without assigning its value
    /// </summary>
    /// <param name="column">The mapped column</param>
    /// <param name="isChanged">True to mark it without inventing an original value; false to clear its flag and recorded original value</param>
    public void SetColumnChange(ColumnMap column, bool isChanged) => SetColumnChange(GetColumnOrdinal(column), isChanged);

    /// <summary>
    /// Gets the mapped column value before its first change after hydration or persistence
    /// </summary>
    /// <param name="column">The mapped column</param>
    /// <returns>The recorded value, or null when no original value was recorded</returns>
    public object? GetOriginalValue(ColumnMap column)
    {
        int ordinal = GetColumnOrdinal(column);
        return _originalValues?[ordinal];
    }

    /// <summary>
    /// Marks all mapped columns as changed without discarding persistence state or recorded original values
    /// </summary>
    public void MarkAllColumnsChanged()
    {
        _changedColumns = ulong.MaxValue;
        if (_columnOrdinals.Count > 64)
        {
            Array.Fill(GetAdditionalChangedColumns(), ulong.MaxValue);
        }
    }

    /// <summary>
    /// Assigns a writable property and records its original value only on the first change after persistence
    /// </summary>
    /// <typeparam name="T">The property type</typeparam>
    /// <param name="field">The property backing field</param>
    /// <param name="value">The new value, including values equal to the current one</param>
    /// <param name="column">The entity-owned column position</param>
    protected void SetColumn<T>(ref T field, T value, int column)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(column);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(column, _columnOrdinals.Count);
        if (_isStored && !IsColumnChanged(column))
        {
            _originalValues ??= new object?[_columnOrdinals.Count];
            _originalValues[column] = field;
        }
        field = value;
        SetColumnChange(column, true);
    }

    /// <summary>
    /// Updates one entity-owned bitmap position and forgets its original value when unmarking it
    /// </summary>
    /// <param name="column">The column position</param>
    /// <param name="isChanged">Whether its bit should be set</param>
    private void SetColumnChange(int column, bool isChanged)
    {
        ulong mask = 1UL << (column % 64);
        if (column < 64)
        {
            _changedColumns = isChanged ? _changedColumns | mask : _changedColumns & ~mask;
        }
        else if (isChanged)
        {
            GetAdditionalChangedColumns()[column / 64 - 1] |= mask;
        }
        else if (_additionalChangedColumns != null)
        {
            _additionalChangedColumns[column / 64 - 1] &= ~mask;
        }
        if (!isChanged && _originalValues != null)
        {
            _originalValues[column] = null;
        }
    }

    /// <summary>
    /// Gets storage for the columns beyond the first sixty-four, allocating it only when needed
    /// </summary>
    /// <returns>The additional bitmap words</returns>
    private ulong[] GetAdditionalChangedColumns() => _additionalChangedColumns ??= new ulong[(_columnOrdinals.Count - 1) / 64];

    /// <summary>
    /// Gets whether one entity-owned position has pending changes
    /// </summary>
    /// <param name="column">The column position</param>
    /// <returns>True when its bit is set</returns>
    private bool IsColumnChanged(int column) => ((column < 64 ? _changedColumns : _additionalChangedColumns?[column / 64 - 1] ?? 0UL) & (1UL << (column % 64))) != 0;

    /// <summary>
    /// Gets the position of a mapped column using the concrete entity's physical table and column names
    /// </summary>
    /// <param name="column">The mapped column</param>
    /// <returns>The entity-owned position</returns>
    /// <exception cref="ArgumentException">Thrown when the map refers to another table or an unknown column</exception>
    private int GetColumnOrdinal(ColumnMap column)
    {
        ArgumentNullException.ThrowIfNull(column);
        if (column.OwningTable.GetName() != _tableName || !_columnOrdinals.TryGetValue(column.Name, out int ordinal))
        {
            throw new ArgumentException("The mapped column does not belong to this entity", nameof(column));
        }
        return ordinal;
    }
}
