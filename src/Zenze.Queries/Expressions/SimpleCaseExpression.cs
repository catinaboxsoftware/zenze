using System;
using System.Collections.Generic;
using Zenze.Queries.Statements;

namespace Zenze.Queries.Expressions;

/// <summary>
/// Represents a simple CASE, comparing an operand to values: <c>CASE operand WHEN value THEN result ... [ELSE result] END</c>
/// (e.g. <c>SqlExpression.Case("o.status").When("paid", "Pagato").When("sent", "Spedito").Else("Altro")</c>).
/// Instances are immutable: every method returns a new expression.
/// </summary>
/// <remarks>Values and results are values: an expression or mapped column is written as-is, a query as a subquery, anything else
/// (strings included) as a parameter. A WHEN NULL branch never matches: use a searched CASE with <c>AddIsNull</c> instead.</remarks>
public class SimpleCaseExpression : IUntypedExpression
{
    /// <summary>
    /// Initializes a simple CASE without branches
    /// </summary>
    internal SimpleCaseExpression(ISqlExpression operand) : this(operand, [], null) { }

    /// <summary>
    /// Initializes a simple CASE with its branches and ELSE result
    /// </summary>
    private SimpleCaseExpression(ISqlExpression operand, IReadOnlyList<(ISqlExpression Value, ISqlExpression Result)> whens, ISqlExpression? elseResult)
    {
        Operand = operand;
        Whens = whens;
        ElseResult = elseResult;
    }

    /// <summary>
    /// Gets the operand compared to the values
    /// </summary>
    public ISqlExpression Operand { get; }

    /// <summary>
    /// Gets the WHEN branches, in order
    /// </summary>
    public IReadOnlyList<(ISqlExpression Value, ISqlExpression Result)> Whens { get; }

    /// <summary>
    /// Gets the ELSE result, or null for none (the CASE is NULL when no branch matches)
    /// </summary>
    public ISqlExpression? ElseResult { get; }

    /// <summary>
    /// Adds a branch: <c>WHEN value THEN result</c>
    /// </summary>
    /// <param name="value">The value the operand is compared to</param>
    /// <param name="result">The result</param>
    /// <returns>A new expression</returns>
    public SimpleCaseExpression When(object? value, object? result) => new(Operand, [.. Whens, (SqlExpression.ToArgument(value), SqlExpression.ToArgument(result))], ElseResult);

    /// <summary>
    /// Sets the result when no branch matches: <c>ELSE result</c>
    /// </summary>
    /// <param name="result">The result</param>
    /// <returns>A new expression</returns>
    public SimpleCaseExpression Else(object? result) => new(Operand, Whens, SqlExpression.ToArgument(result));

    /// <inheritdoc />
    void IQueryStub.AppendQueryStub(QueryBuildContext ctx)
    {
        if (Whens.Count == 0) throw new InvalidOperationException("A CASE expression must have at least one WHEN branch");
        ctx.Sql.Append("CASE ");
        Operand.AppendQueryStub(ctx);
        foreach (var (value, result) in Whens)
        {
            ctx.Sql.Append(" WHEN ");
            value.AppendQueryStub(ctx);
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

/// <summary>
/// Represents a simple CASE on a typed column or expression (<c>CASE column WHEN value THEN result ... [ELSE result] END</c>): the values of the branches must have its type,
/// and are written as the database stores them (e.g. an enumeration as its text)
/// </summary>
/// <typeparam name="T">The .NET type of the operand</typeparam>
public sealed class SimpleCaseExpression<T> : IUntypedExpression
{
    /// <summary>
    /// Holds the typed operand, which converts the values of the branches
    /// </summary>
    private readonly ITypedExpression<T> _operand;

    /// <summary>
    /// Holds the CASE written, with the converted values
    /// </summary>
    private readonly SimpleCaseExpression _case;

    /// <summary>
    /// Creates a CASE on a typed operand, without branches
    /// </summary>
    /// <param name="operand">The typed column or expression</param>
    internal SimpleCaseExpression(ITypedExpression<T> operand) : this(operand, new SimpleCaseExpression(operand)) { }

    /// <summary>
    /// Creates a CASE on a typed operand with the given branches
    /// </summary>
    /// <param name="operand">The typed column or expression</param>
    /// <param name="simpleCase">The CASE with the converted values</param>
    private SimpleCaseExpression(ITypedExpression<T> operand, SimpleCaseExpression simpleCase)
    {
        _operand = operand;
        _case = simpleCase;
    }

    /// <summary>
    /// Adds a branch: <c>WHEN value THEN result</c>
    /// </summary>
    /// <param name="value">The value of the operand, of its type, written as the database stores it</param>
    /// <param name="result">The result: an expression or mapped column is written as-is, anything else as a parameter</param>
    /// <returns>A new expression</returns>
    public SimpleCaseExpression<T> When(T value, object? result) => new(_operand, _case.When(_operand.GetDbValue(value), result));

    /// <summary>
    /// Sets the result when no branch matches: <c>ELSE result</c>
    /// </summary>
    /// <param name="result">The result: an expression or mapped column is written as-is, anything else as a parameter</param>
    /// <returns>A new expression</returns>
    public SimpleCaseExpression<T> Else(object? result) => new(_operand, _case.Else(result));

    /// <inheritdoc />
    /// <exception cref="InvalidOperationException">Thrown when the CASE has no branches</exception>
    void IQueryStub.AppendQueryStub(QueryBuildContext ctx) => _case.AppendTo(ctx);
}
