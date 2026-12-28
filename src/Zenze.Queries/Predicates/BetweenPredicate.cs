using Zenze.Queries.Statements;

namespace Zenze.Queries.Predicates;

/// <summary>
/// Represents a BETWEEN / NOT BETWEEN predicate: <c>operand [NOT] BETWEEN low AND high</c> (bounds included)
/// </summary>
/// <param name="operand">The operand to test</param>
/// <param name="low">The lower bound</param>
/// <param name="high">The upper bound</param>
/// <param name="negated">Whether the predicate is NOT BETWEEN</param>
internal class BetweenPredicate(PredicateOperand operand, PredicateOperand low, PredicateOperand high, bool negated = false) : IPredicate
{
    /// <summary>
    /// Gets the operand to test
    /// </summary>
    public PredicateOperand Operand { get; } = operand;

    /// <summary>
    /// Gets the lower bound
    /// </summary>
    public PredicateOperand Low { get; } = low;

    /// <summary>
    /// Gets the upper bound
    /// </summary>
    public PredicateOperand High { get; } = high;

    /// <summary>
    /// Gets whether the predicate is NOT BETWEEN
    /// </summary>
    public bool Negated { get; } = negated;

    /// <inheritdoc />
    void IQueryStub.AppendQueryStub(QueryBuildContext ctx)
    {
        Operand.AppendTo(ctx);
        ctx.Sql.Append(Negated ? " NOT BETWEEN " : " BETWEEN ");
        Low.AppendTo(ctx);
        ctx.Sql.Append(" AND ");
        High.AppendTo(ctx);
    }
}
