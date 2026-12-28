namespace Zenze.Queries.Clauses;

/// <summary>
/// Represents an operation combining the rows of two queries
/// </summary>
public enum SetOperation
{
    /// <summary>
    /// Represents UNION: the rows of either query
    /// </summary>
    Union,

    /// <summary>
    /// Represents INTERSECT: the rows of both queries (MySQL 8.0.31)
    /// </summary>
    Intersect,

    /// <summary>
    /// Represents EXCEPT: the rows of the first query that are not in the second (MySQL 8.0.31; Oracle: MINUS)
    /// </summary>
    Except
}
