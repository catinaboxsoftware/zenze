using System;
using System.Collections.Generic;
using System.Linq;
using Zenze.Queries.Modifiers;
using Zenze.Queries.Statements;

namespace Zenze.Providers.SqlServer;

/// <summary>
/// Represents the hints of a table in SQL Server, written as <c>WITH (hint, ...)</c> after the table and added to a query with <c>AddTableHint</c>
/// (e.g. <c>AddTableHint("o", TableHint.Index("ix_orders_user"))</c>). Instances are immutable; with a row lock (<c>ForUpdate</c>, <c>ForShare</c>) the hints are written in the same list
/// </summary>
public sealed class TableHint : ITableHint
{
    /// <summary>
    /// Creates the hints from their texts
    /// </summary>
    /// <param name="hints">The hints, as SQL Server writes them</param>
    private TableHint(IReadOnlyList<string> hints) => Hints = hints;

    /// <summary>
    /// Gets the hints, as SQL Server writes them
    /// </summary>
    public IReadOnlyList<string> Hints { get; }

    /// <summary>
    /// Creates the hint that makes the query read the table through some indexes: <c>INDEX ([name])</c>
    /// </summary>
    /// <param name="indexNames">The names of the indexes, at least one</param>
    /// <returns>The hint</returns>
    /// <exception cref="ArgumentException">Thrown when there are no names or a name is empty</exception>
    public static TableHint Index(params string[] indexNames)
    {
        if (indexNames.Length == 0 || indexNames.Any(string.IsNullOrWhiteSpace)) throw new ArgumentException("At least one index name is required, and none can be empty", nameof(indexNames));
        return new([$"INDEX ({string.Join(", ", indexNames.Select(SqlServerDialect.Instance.WrapAlias))})"]);
    }

    /// <summary>
    /// Creates the hint that makes the query seek in an index of the table instead of scanning it: <c>FORCESEEK</c>
    /// </summary>
    /// <returns>The hint</returns>
    public static TableHint ForceSeek() => new(["FORCESEEK"]);

    /// <summary>
    /// Creates the hint that makes the query read the table without waiting for the writes in progress: <c>NOLOCK</c>.
    /// It can read rows that are then rolled back, skip rows or read them twice
    /// </summary>
    /// <returns>The hint</returns>
    public static TableHint NoLock() => new(["NOLOCK"]);

    /// <inheritdoc />
    void ITableHint.Append(QueryBuildContext ctx) => Append(ctx, Hints);

    /// <summary>
    /// Writes a list of hints after a table
    /// </summary>
    /// <param name="ctx">The build context</param>
    /// <param name="hints">The hints</param>
    internal static void Append(QueryBuildContext ctx, IReadOnlyList<string> hints) => ctx.Sql.Append(" WITH (").Append(string.Join(", ", hints)).Append(')');
}
