namespace Zenze.Queries.Predicates;

/// <summary>
/// Represents the type of a predicate, which can be a raw string, a relation between columns, a comparison between a column and a value, or a comparison between two values
/// </summary>
public enum PredicateType
{
    /// <summary>
    /// Represents a raw string predicate, which is a custom predicate that is not parsed or validated by the query builder and is included in the query as-is
    /// </summary>
    Raw,
    /// <summary>
    /// Represents a relation predicate, which compares two columns using a specified operator, such as =, &lt;, &gt;, IN, etc. This type of predicate is used to compare values from different columns in the same or different tables
    /// </summary>
    ColumnRelation,
    /// <summary>
    /// Represents a comparison predicate, which compares a column to a value using a specified operator, such as =, &lt;, &gt;, IN, etc.
    /// </summary>
    Comparison,
    /// <summary>
    /// Represents a value comparison predicate, which compares two values using a specified operator, such as =, &lt;, &gt;, IN, etc.
    /// </summary>
    ValueComparison,
    /// <summary>
    /// Represents a nested predicate collection, which is wrapped in parentheses
    /// </summary>
    Nested
}