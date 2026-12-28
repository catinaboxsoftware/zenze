using Zenze.Queries.Statements;

namespace Zenze.Queries.Expressions;

/// <summary>
/// Represents a column or an expression with the alias it takes in a SELECT, created by <c>As</c> (e.g. <c>o.Total.As("amount")</c>): a new object,
/// so the column or expression it wraps stays as it is and can be used elsewhere without alias. Outside the columns of a SELECT it is written without alias.
/// </summary>
/// <param name="expression">The column or expression</param>
/// <param name="alias">The alias</param>
public sealed class AliasedExpression(ISqlExpression expression, string alias) : IUntypedExpression
{
    /// <summary>
    /// Gets the column or expression
    /// </summary>
    public ISqlExpression Expression { get; } = expression;

    /// <summary>
    /// Gets the alias
    /// </summary>
    public string Alias { get; } = alias;

    /// <inheritdoc />
    void IQueryStub.AppendQueryStub(QueryBuildContext ctx) => Expression.AppendQueryStub(ctx);
}
