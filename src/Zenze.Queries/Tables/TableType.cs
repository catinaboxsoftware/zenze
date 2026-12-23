using Zenze.Queries.Mapping;

namespace Zenze.Queries.Tables;

/// <summary>
/// Represents the kind of source of a FROM or JOIN table
/// </summary>
public enum TableType
{
    /// <summary>
    /// Represents a simple table
    /// </summary>
    Table,

    /// <summary>
    /// Represents a table mapped via a <see cref="TableMapBase"/> instance
    /// </summary>
    TableMap,

    /// <summary>
    /// Represents a nested query
    /// </summary>
    NestedQuery
}