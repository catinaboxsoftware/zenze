using Zenze.Queries.Statements;

namespace Zenze.Queries.Expressions;

/// <summary>
/// Represents a value, written as a parameter. A query is written as a parenthesized subquery.
/// </summary>
/// <param name="value">The value</param>
public class ValueExpression(object? value) : IUntypedExpression
{
    /// <summary>
    /// Gets the value
    /// </summary>
    public object? Value { get; } = value;

    /// <inheritdoc />
    void IQueryStub.AppendQueryStub(QueryBuildContext ctx)
    {
        if (Value is IQuery query)
        {
            ctx.Sql.Append('(');
            query.AppendQueryStub(ctx);
            ctx.Sql.Append(')');
        }
        else
        {
            ctx.Sql.Append(ctx.AddParameter(Value));
        }
    }
}
