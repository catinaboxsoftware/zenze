namespace Zenze.Queries.Predicates;

/// <summary>
/// Represents the operators that can be used in predicates of a query
/// </summary>
public enum Operator
{
    /// <summary>
    /// Represents the equality operator (=) in a predicate
    /// </summary>
    Equals,

    /// <summary>
    /// Represents the inequality operator (&lt;&gt;) in a predicate
    /// </summary>
    NotEquals,

    /// <summary>
    /// Represents the greater than operator (&gt;) in a predicate
    /// </summary>
    GreaterThan,

    /// <summary>
    /// Represents the less than operator (&lt;) in a predicate
    /// </summary>
    LessThan,

    /// <summary>
    /// Represents the greater than or equal operator (&gt;=) in a predicate
    /// </summary>
    GreaterThanOrEqual,

    /// <summary>
    /// Represents the less than or equal operator (&lt;=) in a predicate
    /// </summary>
    LessThanOrEqual,

    /// <summary>
    /// Represents the LIKE operator in a predicate, which is used for pattern matching in strings
    /// </summary>
    Like,

    /// <summary>
    /// Represents the NOT LIKE operator in a predicate, which is used for negating pattern matching in strings
    /// </summary>
    NotLike,

    /// <summary>
    /// Represents the IN operator in a predicate, which is used to check if a value is in a list of values.
    /// The value can be a subquery, an enumerable (each element becomes a parameter: <c>IN (@p0, @p1, ...)</c>)
    /// or a single value (strings and byte arrays are single values). An empty list is written as <c>1 = 0</c> (never true).
    /// </summary>
    In,

    /// <summary>
    /// Represents the NOT IN operator in a predicate, which is used to check if a value is not in a list of values.
    /// The value is handled as for <see cref="In"/>; an empty list is written as <c>1 = 1</c> (always true).
    /// Note: as in standard SQL, a NULL in the list makes the predicate never true, so no rows are returned.
    /// </summary>
    NotIn,

    /// <summary>
    /// Represents the IS NULL operator in a predicate, which is used to check if a value is null
    /// </summary>
    IsNull,

    /// <summary>
    /// Represents the IS NOT NULL operator in a predicate, which is used to check if a value is not null
    /// </summary>
    IsNotNull
}