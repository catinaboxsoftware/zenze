using System;
using Zenze.Queries.Expressions;
using Zenze.Queries.Statements;

namespace Zenze.Queries.Predicates;

/// <summary>
/// Represents a predicate operand
/// </summary>
internal class PredicateOperand : IQueryStub
{
    /// <summary>
    /// Gets or sets the raw SQL of the operand, for <see cref="PredicateOperandType.Raw"/> operands
    /// </summary>
    public string? Raw { get; set; }

    /// <summary>
    /// Gets or sets the column name, optionally qualified, for <see cref="PredicateOperandType.Column"/> operands
    /// </summary>
    public string? ColumnName { get; set; }

    /// <summary>
    /// Gets or sets the value, for <see cref="PredicateOperandType.Value"/> operands: written as a parameter, a query as a subquery, a predicate collection in parentheses
    /// </summary>
    public object? Value { get; set; }

    /// <summary>
    /// Gets or sets the SQL expression, for <see cref="PredicateOperandType.Expression"/> operands
    /// </summary>
    public ISqlExpression? Expression { get; set; }

    /// <summary>
    /// Gets or sets the type of the operand, which determines how the operand is structured and evaluated
    /// </summary>
    public required PredicateOperandType OperandType { get; set; }

    /// <inheritdoc />
    void IQueryStub.AppendQueryStub(QueryBuildContext ctx)
    {
        switch (OperandType)
        {
            case PredicateOperandType.Column:
                if (String.IsNullOrEmpty(ColumnName)) throw new InvalidOperationException("ColumnName must be set for Column type operand");
                ctx.Sql.Append(ctx.Dialect.WrapColumnName(ColumnName));
                break;
            case PredicateOperandType.Value:
                if (Value is IQuery query)
                {
                    ctx.Sql.Append('(');
                    query.AppendQueryStub(ctx);
                    ctx.Sql.Append(')');
                }
                else if (Value is PredicateCollection predicateCollection)
                {
                    ctx.Sql.Append('(');
                    predicateCollection.AppendTo(ctx);
                    ctx.Sql.Append(')');
                }
                else
                {
                    ctx.Sql.Append(ctx.AddParameter(Value));
                }
                break;
            case PredicateOperandType.Expression:
                if (Expression == null) throw new InvalidOperationException("Expression must be set for Expression type operand");
                Expression.AppendQueryStub(ctx);
                break;
            case PredicateOperandType.Raw:
                if (String.IsNullOrEmpty(Raw)) throw new InvalidOperationException("Raw must be set for Raw type operand");
                ctx.Sql.Append(Raw);
                break;
            default:
                throw new InvalidOperationException("Invalid operand type");
        }
    }
}