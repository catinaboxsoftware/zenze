using Zenze.Queries;

namespace Zenze.Providers.MySql;

/// <summary>
/// Makes an UPDATE or a DELETE skip the rows MySQL and MariaDB would refuse, with <c>UPDATE IGNORE</c> and <c>DELETE IGNORE</c>: the rows that conflict on a unique key
/// or break a foreign key or a CHECK are skipped, and other errors become warnings, with the value adjusted; the rows written are counted.
/// Use <see cref="Instance"/> with the crudder (e.g. <c>UpdateAsync(entity, MySqlIgnore.Instance)</c>), or <c>Ignore()</c> on a query
/// </summary>
public sealed class MySqlIgnore : IStatementModifier
{
    private MySqlIgnore()
    {
    }

    /// <summary>
    /// Gets the modifier
    /// </summary>
    public static MySqlIgnore Instance { get; } = new();

    /// <inheritdoc />
    public void Append(QueryBuildContext ctx) => ctx.Sql.Append("IGNORE ");
}
