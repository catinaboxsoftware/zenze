using System;
using System.Collections.Generic;
using Zenze.Queries.Predicates;
using Zenze.Queries.Statements;

namespace Zenze.Queries.Expressions;

/// <summary>
/// Represents a searched CASE: <c>CASE WHEN condition THEN result ... [ELSE result] END</c>
/// (e.g. <c>SqlExpression.Case().When(w => w.AddComparison("o.status", "paid"), SqlExpression.Column("o.total")).Else(0)</c>).
/// Instances are immutable: every method returns a new expression.
/// </summary>
/// <remarks>Results are values: an expression or mapped column is written as-is, a query as a subquery, anything else
/// (strings included) as a parameter. Use <see cref="SqlExpression.Column(string)"/> for a column by name.</remarks>
public class CaseExpression : IUntypedExpression
{
    /// <summary>
    /// Initializes a CASE with its branches and ELSE result
    /// </summary>
    private CaseExpression(IReadOnlyList<(PredicateCollection Condition, ISqlExpression Result)> whens, ISqlExpression? elseResult)
    {
        Whens = whens;
        ElseResult = elseResult;
    }

    /// <summary>
    /// Gets an empty CASE: add at least one WHEN
    /// </summary>
    internal static CaseExpression Empty { get; } = new([], null);

    /// <summary>
    /// Gets the WHEN branches, in order
    /// </summary>
    public IReadOnlyList<(PredicateCollection Condition, ISqlExpression Result)> Whens { get; }

    /// <summary>
    /// Gets the ELSE result, or null for none (the CASE is NULL when no branch matches)
    /// </summary>
    public ISqlExpression? ElseResult { get; }

    /// <summary>
    /// Adds a branch: <c>WHEN condition THEN result</c>
    /// </summary>
    /// <param name="condition">The condition</param>
    /// <param name="result">The result: an expression or mapped column is written as-is, anything else as a parameter</param>
    /// <returns>A new expression</returns>
    public CaseExpression When(PredicateCollection condition, object? result)
    {
        ArgumentNullException.ThrowIfNull(condition);
        if (condition.LinkedPredicates.Count == 0) throw new ArgumentException("A WHEN condition cannot be empty", nameof(condition));
        return new([.. Whens, (condition, SqlExpression.ToArgument(result))], ElseResult);
    }

    /// <summary>
    /// Adds a branch, building the condition with a predicate collection: <c>WHEN condition THEN result</c>
    /// (e.g. <c>When(w => w.AddComparison("o.total", 100, Operator.GreaterThan).AddIsNotNull("o.paid_at"), "big")</c>)
    /// </summary>
    /// <param name="condition">Builds the condition on an empty predicate collection</param>
    /// <param name="result">The result: an expression or mapped column is written as-is, anything else as a parameter</param>
    /// <returns>A new expression</returns>
    public CaseExpression When(Func<PredicateCollection, PredicateCollection> condition, object? result) => When(condition(new PredicateCollection()), result);

    /// <summary>
    /// Adds a branch on an equality: <c>WHEN column = value THEN result</c>
    /// </summary>
    /// <param name="columnName">The column name, optionally qualified</param>
    /// <param name="value">The value the column is compared to</param>
    /// <param name="result">The result: an expression or mapped column is written as-is, anything else as a parameter</param>
    /// <returns>A new expression</returns>
    public CaseExpression When(string columnName, object? value, object? result) => When(new PredicateCollection().AddComparison(columnName, value), result);

    /// <summary>
    /// Sets the result when no branch matches: <c>ELSE result</c>
    /// </summary>
    /// <param name="result">The result: an expression or mapped column is written as-is, anything else as a parameter</param>
    /// <returns>A new expression</returns>
    public CaseExpression Else(object? result) => new(Whens, SqlExpression.ToArgument(result));

    /// <inheritdoc />
    void IQueryStub.AppendQueryStub(QueryBuildContext ctx)
    {
        if (Whens.Count == 0) throw new InvalidOperationException("A CASE expression must have at least one WHEN branch");
        ctx.Sql.Append("CASE");
        foreach (var (condition, result) in Whens)
        {
            ctx.Sql.Append(" WHEN ");
            condition.AppendTo(ctx);
            ctx.Sql.Append(" THEN ");
            result.AppendQueryStub(ctx);
        }
        if (ElseResult != null)
        {
            ctx.Sql.Append(" ELSE ");
            ElseResult.AppendQueryStub(ctx);
        }
        ctx.Sql.Append(" END");
    }
}
