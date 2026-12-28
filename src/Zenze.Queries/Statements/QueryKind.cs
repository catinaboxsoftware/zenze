namespace Zenze.Queries.Statements;

/// <summary>
/// Identifies the statement of a query, for the dialect that writes its modifiers
/// </summary>
public enum QueryKind
{
    /// <summary>
    /// Represents a SELECT
    /// </summary>
    Select,

    /// <summary>
    /// Represents an INSERT
    /// </summary>
    Insert,

    /// <summary>
    /// Represents an UPDATE
    /// </summary>
    Update,

    /// <summary>
    /// Represents a DELETE
    /// </summary>
    Delete
}
