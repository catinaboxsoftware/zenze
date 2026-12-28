using Zenze.Queries.Modifiers;
using Zenze.Queries.Statements;

namespace Zenze.Providers.Sqlite;

/// <summary>
/// Adds the <c>OR IGNORE</c> modifier of SQLite to the UPDATE queries
/// </summary>
public static class SqliteUpdateQueryExtensions
{
    /// <summary>
    /// Skips the rows SQLite would refuse, with <c>UPDATE OR IGNORE</c>
    /// </summary>
    /// <param name="query">The query</param>
    /// <returns>The updated query</returns>
    public static UpdateQuery Ignore(this UpdateQuery query) => query.AddModifier(IgnoreModifier.Instance);
}
