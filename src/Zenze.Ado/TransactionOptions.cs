using System;
using System.Data;

namespace Zenze.Ado;

/// <summary>
/// Represents the options of a transaction, given where it begins.
/// They are properties and not constructor parameters, so that a new option can be added without changing the calls already written.
/// </summary>
public sealed record TransactionOptions
{
    /// <summary>
    /// Gets the isolation level, applied by the database as its driver does (e.g. SQLite turns read committed into serializable),
    /// or <see cref="IsolationLevel.Unspecified"/>, the default, for the one of a transaction begun without options
    /// </summary>
    public IsolationLevel IsolationLevel { get; init; } = IsolationLevel.Unspecified;

    /// <summary>
    /// Gets how long, in milliseconds, the transaction waits for a lock held by another one before failing, or null (the default) for the wait of the server.
    /// It is <see cref="INFINITE_LOCK_WAIT"/> to wait without a limit; zero is refused, since the databases give it opposite meanings (no wait, or no limit).
    /// The databases apply it for each wait of a lock and not for the whole transaction, and MySQL and MariaDB in whole seconds, rounded up.
    /// It is set where the transaction begins and put back when it is over, so it needs a <c>QuerySession</c> (which knows the database) and a transaction begun by the session:
    /// the one of another cannot be changed. SQLite has no such wait, and refuses it.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the value is zero, or more than <see cref="int.MaxValue"/> and not <see cref="INFINITE_LOCK_WAIT"/></exception>
    public uint? LockWaitTimeoutMs
    {
        get;
        init
        {
            if (value == 0 || (value > int.MaxValue && value != INFINITE_LOCK_WAIT)) throw new ArgumentOutOfRangeException(nameof(value), value, "The wait for a lock must be at least 1 millisecond and at most Int32.MaxValue, or INFINITE_LOCK_WAIT");
            field = value;
        }
    }

    /// <summary>
    /// Holds the value of <see cref="LockWaitTimeoutMs"/> that makes the transaction wait for a lock without a limit
    /// </summary>
    public const uint INFINITE_LOCK_WAIT = uint.MaxValue;
}
