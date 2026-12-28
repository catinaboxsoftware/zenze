using Zenze.Queries.Mapping;

namespace Zenze.Queries.Clauses;

/// <summary>
/// Represents the type of a selected column
/// </summary>
public enum SelectColumnType
{
    /// <summary>
    /// Represents a simple column
    /// </summary>
    Column,

    /// <summary>
    /// Represents a raw string column, which is a custom column that is not parsed or validated by the query builder and is included in the query as-is
    /// </summary>
    Raw,

    /// <summary>
    /// Represents all the columns (*), optionally restricted to a table name, alias or <see cref="TableMapBase"/>
    /// </summary>
    AllColumns,

    /// <summary>
    /// Represents an SQL expression, mapped columns included (function call, column, value or raw SQL), see <see cref="Expressions.SqlExpression"/>
    /// </summary>
    Expression
}