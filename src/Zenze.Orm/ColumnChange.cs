using Zenze.Queries.Mapping;

namespace Zenze.Orm;

/// <summary>
/// Represents a column written by a crudder, with its value before and after the write
/// </summary>
/// <param name="Column">The column</param>
/// <param name="OldValue">The value before the write: null for an insert, the value read from the database (or set before the first change) for an update</param>
/// <param name="NewValue">The value written, as the property of the entity holds it (e.g. the enumeration member, not the text stored in the database)</param>
public sealed record ColumnChange(ColumnMapBase Column, object? OldValue, object? NewValue);
