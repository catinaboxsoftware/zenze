using System.Collections.Generic;
using Zenze.Queries.Dialects;

namespace Zenze.Queries.Mapping;

/// <summary>
/// Represents a mapping of a table in the database, including its name and columns. As you can have multiple mappings for the same table (e.g. in different queries), the table map also includes an optional alias to distinguish between them
/// </summary>
public interface ITableMap : IQueryStub
{
    /// <summary>
    /// Gets the name of the table in the database
    /// </summary>
    string Name { get; }
    /// <summary>
    /// Gets the schema of the table (on MySQL and MariaDB, its database), or null to use the default one of the connection
    /// </summary>
    string? Schema { get; }
    /// <summary>
    /// Gets the alias of the table, if any. The alias belongs to the instance and cannot be overridden in a query:
    /// to use the same table with different aliases (e.g. in a self-join), create one instance per alias.
    /// Mapped columns read it through <see cref="IColumnMap.OwningTable"/>.
    /// </summary>
    string? Alias { get; }
    /// <summary>
    /// Gets the collection of column mappings for this table
    /// </summary>
    IEnumerable<IColumnMap> Columns { get; }
    /// <summary>
    /// Gets the columns of the primary key, in order, or none when the map does not declare it
    /// </summary>
    IReadOnlyList<IColumnMap> PrimaryKey { get; }

    /// <summary>
    /// Gets the full table name, with the schema and the alias when they are set (e.g. "Users AS u", "shop.Orders" or "Orders")
    /// </summary>
    /// <param name="dialect">The SQL dialect to use for formatting the table name</param>
    /// <param name="includeAlias">Whether to include the alias in the returned table name</param>
    /// <returns>The full table name, optionally including the alias</returns>
    string GetFullTableName(SqlDialectBase dialect, bool includeAlias = true);
}