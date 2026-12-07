namespace Zenze.Queries;

/// <summary>
/// Identifies the statement of a query, for the dialect that writes its modifiers
/// </summary>
public enum QueryKind
{
    /// <summary>
    /// A SELECT
    /// </summary>
    Select,

    /// <summary>
    /// An INSERT
    /// </summary>
    Insert,

    /// <summary>
    /// An UPDATE
    /// </summary>
    Update,

    /// <summary>
    /// A DELETE
    /// </summary>
    Delete
}
