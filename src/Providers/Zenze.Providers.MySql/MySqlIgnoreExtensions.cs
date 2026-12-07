using Zenze.Queries;

namespace Zenze.Providers.MySql;

/// <summary>
/// Adds the <c>IGNORE</c> modifier of MySQL and MariaDB to the UPDATE and DELETE queries
/// </summary>
public static class MySqlIgnoreExtensions
{
    /// <summary>
    /// Skips the rows MySQL or MariaDB would refuse, with <c>UPDATE IGNORE</c>
    /// </summary>
    /// <param name="query">The query</param>
    /// <returns>The updated query</returns>
    public static UpdateQuery Ignore(this UpdateQuery query) => query.AddModifier(IgnoreModifier.Instance);

    /// <summary>
    /// Skips the rows MySQL or MariaDB would refuse to delete, with <c>DELETE IGNORE</c>
    /// </summary>
    /// <param name="query">The query</param>
    /// <returns>The updated query</returns>
    public static DeleteQuery Ignore(this DeleteQuery query) => query.AddModifier(IgnoreModifier.Instance);
}
