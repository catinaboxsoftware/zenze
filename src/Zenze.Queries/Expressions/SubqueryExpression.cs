using System;
using Zenze.Queries.Statements;

namespace Zenze.Queries.Expressions;

/// <summary>
/// Represents a select query used as a value, in parentheses: <c>(SELECT ...)</c>, to give where an expression is expected (an argument of a function, an operand of an operation, the result of a CASE, a selected column)
/// </summary>
public sealed class SubqueryExpression : IUntypedExpression
{
    /// <summary>
    /// Creates the expression
    /// </summary>
    /// <param name="query">The select query, which must return one column and at most one row where the database requires it</param>
    /// <exception cref="ArgumentNullException">Thrown when the query is null</exception>
    public SubqueryExpression(SelectQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);
        Query = query;
    }

    /// <summary>
    /// Gets the select query
    /// </summary>
    public SelectQuery Query { get; }

    /// <inheritdoc />
    void IQueryStub.AppendQueryStub(QueryBuildContext ctx)
    {
        ctx.Sql.Append('(');
        Query.AppendTo(ctx);
        ctx.Sql.Append(')');
    }
}
