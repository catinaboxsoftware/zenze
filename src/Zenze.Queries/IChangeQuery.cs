using Zenze.Queries.Mapping;

namespace Zenze.Queries;

/// <summary>
/// Gives the session the table a query changes, whose triggers can change how the rows are counted
/// </summary>
internal interface IChangeQuery
{
    /// <summary>
    /// Gets the mapped table the query changes, or null for a query that only reads or a table given by name
    /// </summary>
    TableMapBase? ChangedTable { get; }
}
