using Zenze.Queries.Dialects;
using Zenze.Queries.Expressions;

namespace Zenze.Queries.Mapping;

/// <summary>
/// Represents a mapping of a column in the database, including its name and the table it belongs to.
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
    /// Gets whether the column belongs to the primary key
    /// </summary>
    bool IsPrimaryKey { get; }

    /// <summary>
    /// Gets whether the column is computed by the database and cannot be assigned explicitly
    /// </summary>
    bool IsGenerated { get; }

    /// <summary>
    /// Gets whether the database assigns an incremental number when the column is omitted on insert
    /// </summary>
    bool IsAutoIncrement { get; }

    /// <summary>
    /// Gets whether the database can assign the column value on insert, including defaults and generated values
    /// </summary>
    bool IsSetOnInsert { get; }

    /// <summary>
    /// Gets whether the database can change the column on update, including calculations and ON UPDATE clauses
    /// </summary>
    bool IsUpdatedOnUpdate { get; }

    /// <summary>
    /// Gets whether the column changes at every update of the row, so that the crudders use it to refuse the update and the delete of a row changed by someone else after it was read
    /// </summary>
    bool IsConcurrencyToken { get; }

    /// <summary>
    /// Gets the full column name, including the table name (or alias, if set)
    /// </summary>
    /// <param name="dialect">The SQL dialect to use for formatting the column name</param>
    /// <returns>The full column name, including the table name or alias</returns>
    string GetFullColumnName(SqlDialectBase dialect);
}
