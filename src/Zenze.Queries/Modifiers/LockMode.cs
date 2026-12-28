namespace Zenze.Queries.Modifiers;

/// <summary>
/// Represents the row lock taken by a SELECT query
/// </summary>
public enum LockMode
{
    /// <summary>
    /// Represents an exclusive lock on the selected rows (FOR UPDATE)
    /// </summary>
    Update,

    /// <summary>
    /// Represents a shared lock on the selected rows (FOR SHARE / LOCK IN SHARE MODE)
    /// </summary>
    Share
}
