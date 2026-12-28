using System;
using Zenze.Queries.Expressions;
using Zenze.Queries.Statements;

namespace Zenze.Queries.Clauses;

/// <summary>
/// Represents a column of the ORDER BY clause: a column name, a mapped column or a raw expression
/// </summary>
internal class OrderByColumn : IQueryStub
{
    /// <summary>
    /// Gets or sets the column name (optionally qualified, e.g. "u.name")
    /// </summary>
    public string? ColumnName { get; set; }

    /// <summary>
    /// Gets or sets an SQL expression (e.g. <c>SqlExpression.Count()</c>)
    /// </summary>
    public ISqlExpression? Expression { get; set; }

    /// <summary>
    /// Gets or sets a raw expression, written as-is (including any direction it contains)
    /// </summary>
    public string? Raw { get; set; }

    /// <summary>
    /// Gets or sets the sort direction. Ignored for raw expressions.
    /// </summary>
    public SortDirection Direction { get; set; } = SortDirection.Ascending;

    /// <inheritdoc />
    void IQueryStub.AppendQueryStub(QueryBuildContext ctx)
    {
        if (!String.IsNullOrEmpty(Raw))
        {
            ctx.Sql.Append(Raw);
            return;
        }

        if (Expression != null) Expression.AppendQueryStub(ctx);
        else if (!String.IsNullOrEmpty(ColumnName)) ctx.Sql.Append(ctx.Dialect.WrapColumnName(ColumnName));
        else throw new InvalidOperationException("One of ColumnName, Expression or Raw must be set for an ORDER BY column");

        ctx.Sql.Append(Direction == SortDirection.Descending ? " DESC" : " ASC");
    }
}
