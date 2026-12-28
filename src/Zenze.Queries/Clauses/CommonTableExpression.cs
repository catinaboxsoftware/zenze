using System.Collections.Generic;
using System.Linq;
using Zenze.Queries.Statements;

namespace Zenze.Queries.Clauses;

/// <summary>
/// Represents a common table expression of a WITH clause: <c>name (columns) AS (query)</c>
/// </summary>
/// <param name="name">The name of the CTE, used to reference it in the query (e.g. in From)</param>
/// <param name="query">The query defining the CTE</param>
/// <param name="columnNames">The optional column names of the CTE</param>
public class CommonTableExpression(string name, IQuery query, IReadOnlyList<string> columnNames) : IQueryStub
{
    /// <summary>
    /// Gets the name of the CTE
    /// </summary>
    public string Name { get; } = name;

    /// <summary>
    /// Gets the query defining the CTE
    /// </summary>
    public IQuery Query { get; } = query;

    /// <summary>
    /// Gets the optional column names of the CTE
    /// </summary>
    public IReadOnlyList<string> ColumnNames { get; } = columnNames;

    /// <inheritdoc />
    void IQueryStub.AppendQueryStub(QueryBuildContext ctx)
    {
        ctx.Sql.Append(ctx.Dialect.WrapTableName(Name));
        if (ColumnNames.Count > 0) ctx.Sql.Append(" (").Append(string.Join(", ", ColumnNames.Select(ctx.Dialect.WrapColumnName))).Append(')');
        ctx.Sql.Append(" AS (");
        Query.AppendQueryStub(ctx);
        ctx.Sql.Append(')');
    }
}
