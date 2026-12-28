using Zenze.Queries.Statements;

namespace Zenze.Queries.Expressions;

/// <summary>
/// Represents a conversion to a portable type: the dialect writes it with the type name of its database
/// </summary>
/// <param name="expression">The expression to convert</param>
/// <param name="type">The portable target type</param>
public sealed class PortableCastExpression(ISqlExpression expression, SqlDataType type) : IUntypedExpression
{
    /// <summary>
    /// Gets the expression to convert
    /// </summary>
    public ISqlExpression Expression { get; } = expression;

    /// <summary>
    /// Gets the portable target type
    /// </summary>
    public SqlDataType Type { get; } = type;

    /// <inheritdoc />
    void IQueryStub.AppendQueryStub(QueryBuildContext ctx) => ctx.Dialect.AppendCast(ctx, Expression, Type);
}
