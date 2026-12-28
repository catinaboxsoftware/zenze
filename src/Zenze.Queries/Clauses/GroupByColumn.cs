using System;
using Zenze.Queries.Expressions;
using Zenze.Queries.Statements;

namespace Zenze.Queries.Clauses;

/// <summary>
/// Represents a column of the GROUP BY clause: a column name, a mapped column or a raw expression
/// </summary>
public class GroupByColumn : IQueryStub
{
    /// <summary>
    /// Gets or sets the column name (optionally qualified, e.g. "u.country")
    /// </summary>
    public string? ColumnName { get; set; }

    /// <summary>
    /// Gets or sets an SQL expression (e.g. <c>SqlExpression.Count()</c>)
    /// </summary>
    public ISqlExpression? Expression { get; set; }

    /// <summary>
    /// Gets or sets a raw expression, written as-is
    /// </summary>
    public string? Raw { get; set; }

    /// <inheritdoc />
    void IQueryStub.AppendQueryStub(QueryBuildContext ctx)
    {
        if (!String.IsNullOrEmpty(Raw)) ctx.Sql.Append(Raw);
        else if (Expression != null) Expression.AppendQueryStub(ctx);
        else if (!String.IsNullOrEmpty(ColumnName)) ctx.Sql.Append(ctx.Dialect.WrapColumnName(ColumnName));
        else throw new InvalidOperationException("One of ColumnName, Expression or Raw must be set for a GROUP BY column");
    }
}
