using Zenze.Queries.Modifiers;
using Zenze.Queries.Statements;

namespace Zenze.Providers.MySql;

/// <summary>
/// Provides the MySQL and MariaDB clauses of a DELETE
/// </summary>
public static class MySqlDeleteQueryExtensions
{
    /// <summary>
    /// Skips the rows MySQL or MariaDB would refuse to delete, with <c>DELETE IGNORE</c>
    /// </summary>
    /// <param name="query">The query</param>
    /// <returns>The updated query</returns>
    public static DeleteQuery Ignore(this DeleteQuery query) => query.AddModifier(IgnoreModifier.Instance);
}
