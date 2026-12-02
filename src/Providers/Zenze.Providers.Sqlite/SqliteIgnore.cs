using Zenze.Queries;

namespace Zenze.Providers.Sqlite;

/// <summary>
/// Makes an UPDATE skip the rows SQLite would refuse, with <c>UPDATE OR IGNORE</c>: the rows that violate a UNIQUE, PRIMARY KEY, NOT NULL or CHECK constraint are skipped,
/// a foreign key violation is still an error. SQLite has no such DELETE.
/// Use <see cref="Instance"/> with the crudder (e.g. <c>UpdateAsync(entity, SqliteIgnore.Instance)</c>), or <c>Ignore()</c> on a query
/// </summary>
public sealed class SqliteIgnore : IStatementModifier
{
    private SqliteIgnore()
    {
    }

    /// <summary>
    /// Gets the modifier
    /// </summary>
    public static SqliteIgnore Instance { get; } = new();

    /// <inheritdoc />
    public void Append(QueryBuildContext ctx) => ctx.Sql.Append("OR IGNORE ");
}
