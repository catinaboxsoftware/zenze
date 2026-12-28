namespace Zenze.Queries.Clauses;

/// <summary>
/// Represents the super-aggregate rows added to the GROUP BY result
/// </summary>
public enum GroupingMode
{
    /// <summary>
    /// Represents no super-aggregate rows
    /// </summary>
    None,

    /// <summary>
    /// Represents ROLLUP: a subtotal row for each level of the grouping, from right to left, and a grand total row
    /// </summary>
    Rollup,

    /// <summary>
    /// Represents CUBE: a subtotal row for every combination of the grouping columns, and a grand total row (not supported by MySQL)
    /// </summary>
    Cube
}
