namespace Zenze.Queries.Modifiers;

/// <summary>
/// Makes an INSERT, UPDATE or DELETE skip the rows the database would refuse, with the form and the meaning the database gives it:
/// <c>INSERT IGNORE</c>, <c>UPDATE IGNORE</c> and <c>DELETE IGNORE</c> on MySQL and MariaDB, <c>INSERT OR IGNORE</c> and <c>UPDATE OR IGNORE</c> on SQLite,
/// <c>ON CONFLICT DO NOTHING</c> on the other databases for the INSERT. A dialect without the form for a statement refuses it when the query is built.
/// </summary>
public sealed class IgnoreModifier : IQueryModifier
{
    /// <summary>
    /// Prevents other instances: the modifier has no state
    /// </summary>
    private IgnoreModifier()
    {
    }

    /// <summary>
    /// Gets the modifier
    /// </summary>
    public static IgnoreModifier Instance { get; } = new();
}
