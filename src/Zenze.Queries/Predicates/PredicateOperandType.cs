namespace Zenze.Queries.Predicates;

/// <summary>
/// Represents the type of a predicate operand
/// </summary>
public enum PredicateOperandType
{
    /// <summary>
    /// Represents a simple column
    /// </summary>
    Column,

    /// <summary>
    /// Represents a value which gets parameterized during query building. It could either be a literal value, a subquery, or a collection of predicates.
    /// </summary>
    Value,

    /// <summary>
    /// Represents a raw expression, which is included in the query as-is
    /// </summary>
    Raw,

    /// <summary>
    /// Represents an SQL expression, mapped columns included (function call, column, value or raw SQL), see <see cref="Expressions.SqlExpression"/>
    /// </summary>
    Expression
}