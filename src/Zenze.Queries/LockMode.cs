namespace Zenze.Queries;

/// <summary>
/// Represents the row lock taken by a SELECT query
/// </summary>
public enum LockMode
{
    /// <summary>
    /// Exclusive lock on the selected rows (FOR UPDATE)
    /// </summary>
    Update,
    /// <summary>
    /// Shared lock on the selected rows (FOR SHARE / LOCK IN SHARE MODE)
    /// </summary>
    Share
}
