namespace Zenze.Queries;

/// <summary>
/// Represents the type of a JOIN clause
/// </summary>
public enum JoinType
{
    /// <summary>
    /// INNER JOIN: only rows with a match in both tables
    /// </summary>
    Inner,
    /// <summary>
    /// LEFT JOIN: all rows of the left table, with the matching rows of the joined table (or NULL)
    /// </summary>
    Left,
    /// <summary>
    /// RIGHT JOIN: all rows of the joined table, with the matching rows of the left table (or NULL)
    /// </summary>
    Right,
    /// <summary>
    /// FULL JOIN: all rows of both tables, matched where possible. Not supported by every database (e.g. MySQL)
    /// </summary>
    Full,
    /// <summary>
    /// CROSS JOIN: every row of the left tables combined with every row of the joined table, without a condition
    /// </summary>
    Cross
}
