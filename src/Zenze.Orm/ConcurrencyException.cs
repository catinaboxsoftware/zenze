using System;

namespace Zenze.Orm;

/// <summary>
/// Thrown by the update and the delete of an entity when its row was changed or deleted after it was read, as its concurrency column says: nothing was written.
/// Read the row again with <c>RefreshAsync</c> and repeat the change, or let the user choose
/// </summary>
/// <param name="message">The message</param>
/// <param name="entity">The entity not written</param>
public sealed class ConcurrencyException(string message, object entity) : Exception(message)
{
    /// <summary>
    /// Gets the entity not written, with its changes still marked
    /// </summary>
    public object Entity { get; } = entity;
}
