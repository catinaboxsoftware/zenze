namespace Zenze.Queries.Modifiers;

/// <summary>
/// Represents the lock a SELECT takes on the rows it reads, until the end of the transaction
/// </summary>
/// <param name="Mode">The lock mode</param>
/// <param name="Wait">The behavior when the rows are already locked</param>
public readonly record struct RowLock(LockMode Mode, LockWait Wait);
