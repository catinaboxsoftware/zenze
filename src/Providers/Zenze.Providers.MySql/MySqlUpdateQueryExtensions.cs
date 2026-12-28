using Zenze.Queries.Modifiers;
using Zenze.Queries.Statements;

namespace Zenze.Providers.MySql;

/// <summary>
/// Provides the MySQL and MariaDB clauses of an UPDATE
/// </summary>
public static class MySqlUpdateQueryExtensions
{
    /// <summary>
    /// Skips the rows MySQL or MariaDB would refuse, with <c>UPDATE IGNORE</c>
    /// </summary>
    /// <param name="query">The query</param>
    /// <returns>The updated query</returns>
    public static UpdateQuery Ignore(this UpdateQuery query) => query.AddModifier(IgnoreModifier.Instance);
}
