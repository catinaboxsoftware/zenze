using System.Data;

namespace Zenze.Ado;

/// <summary>
/// The options of a transaction, given where it begins.
/// They are properties and not constructor parameters, so that a new option can be added without changing the calls already written.
/// </summary>
public sealed record TransactionOptions
{
    /// <summary>
    /// Gets the isolation level, applied by the database as its driver does (e.g. SQLite turns read committed into serializable),
    /// or <see cref="IsolationLevel.Unspecified"/>, the default, for the one of a transaction begun without options
    /// </summary>
    public IsolationLevel IsolationLevel { get; init; } = IsolationLevel.Unspecified;
}
