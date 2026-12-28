namespace Zenze.Queries.Modifiers;

/// <summary>
/// Represents how a locking SELECT behaves when the rows are already locked by another transaction
/// </summary>
public enum LockWait
{
    /// <summary>
    /// Waits for the lock to be released (default behavior)
    /// </summary>
    Wait,

    /// <summary>
    /// Fails immediately with an error (NOWAIT)
    /// </summary>
    NoWait,

    /// <summary>
    /// Skips the locked rows (SKIP LOCKED)
    /// </summary>
    SkipLocked
}
