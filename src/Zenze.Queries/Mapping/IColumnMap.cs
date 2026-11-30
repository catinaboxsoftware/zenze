using System;
using Zenze.Queries.Dialects;
using Zenze.Queries.Expressions;

namespace Zenze.Queries.Mapping;

/// <summary>
/// Represents a mapping of a column in the database, including its name, type, and the table it belongs to.
/// A mapped column is an SQL expression, so it can be used wherever an <see cref="ISqlExpression"/> is accepted.
/// </summary>
public interface IColumnMap : ISqlExpression
{
    /// <summary>
    /// Gets the table that this column belongs to
    /// </summary>
    ITableMap OwningTable { get; }
    /// <summary>
    /// Gets the name of the column in the database
    /// </summary>
    string Name { get; }
    /// <summary>
    /// Gets the .NET type of the values of the column
    /// </summary>
    Type Type { get; }

    /// <summary>
    /// Gets the full column name, including the table name (or alias, if set)
    /// </summary>
    /// <param name="dialect">The SQL dialect to use for formatting the column name</param>
    /// <returns>The full column name, including the table name or alias</returns>
    string GetFullColumnName(SqlDialectBase dialect);
}
