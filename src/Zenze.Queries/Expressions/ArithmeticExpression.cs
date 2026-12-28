using System;
using Zenze.Queries.Statements;

namespace Zenze.Queries.Expressions;

/// <summary>
/// Represents an arithmetic operation between two operands: <c>left op right</c> (e.g. <c>o.price * o.qty</c>).
/// An operand that is itself an arithmetic operation is written in parentheses, so the order of evaluation is always the one of the expression tree.
/// </summary>
/// <remarks>Division of two integers truncates in some databases (PostgreSQL, SQL Server, SQLite) and not in others (MySQL):
/// cast one operand to a decimal type when a decimal result is needed.</remarks>
/// <param name="left">The left operand</param>
/// <param name="op">The operator</param>
/// <param name="right">The right operand</param>
public class ArithmeticExpression(ISqlExpression left, ArithmeticOperator op, ISqlExpression right) : IUntypedExpression
{
    /// <summary>
    /// Gets the left operand
    /// </summary>
    public ISqlExpression Left { get; } = left;

    /// <summary>
    /// Gets the operator
    /// </summary>
    public ArithmeticOperator Operator { get; } = op;

    /// <summary>
    /// Gets the right operand
    /// </summary>
    public ISqlExpression Right { get; } = right;

    /// <inheritdoc />
    void IQueryStub.AppendQueryStub(QueryBuildContext ctx)
    {
        AppendOperand(ctx, Left);
        ctx.Sql.Append(Operator switch
        {
            ArithmeticOperator.Add => " + ",
            ArithmeticOperator.Subtract => " - ",
            ArithmeticOperator.Multiply => " * ",
            ArithmeticOperator.Divide => " / ",
            _ => throw new InvalidOperationException($"Unsupported arithmetic operator: {Operator}")
        });
        AppendOperand(ctx, Right);
    }

    /// <summary>
    /// Writes an operand, in parentheses when it is itself an arithmetic operation
    /// </summary>
    private static void AppendOperand(QueryBuildContext ctx, ISqlExpression operand)
    {
        if (operand is ArithmeticExpression)
        {
            ctx.Sql.Append('(');
            operand.AppendQueryStub(ctx);
            ctx.Sql.Append(')');
        }
        else
        {
            operand.AppendQueryStub(ctx);
        }
    }
}
