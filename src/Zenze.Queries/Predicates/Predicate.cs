using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Zenze.Queries.Statements;
using PredicateOperator = Zenze.Queries.Predicates.Operator;

namespace Zenze.Queries.Predicates;

/// <summary>
/// Represents a structured predicate (left operand, operator, right operand) or a raw predicate
/// </summary>
internal class Predicate : IPredicate
{
    /// <summary>
    /// Gets or sets the type of the predicate, which determines how the predicate is structured and evaluated
    /// </summary>
    public PredicateType PredicateType { get; set; }

    /// <summary>
    /// Gets or sets the raw predicate expression, if this predicate is defined as a raw string rather than structured components
    /// </summary>
    public string? Raw { get; set; }

    /// <summary>
    /// Gets or sets the left-hand side operand of the predicate
    /// </summary>
    public PredicateOperand? LeftOperand { get; set; }

    /// <summary>
    /// Gets or sets the operator of the predicate, such as =, &lt;, &gt;, IN, etc.
    /// </summary>
    public Operator? Operator { get; set; }

    /// <summary>
    /// Gets or sets the value of the right-hand side of the predicate
    /// </summary>
    public PredicateOperand? RightOperand { get; set; }

    /// <summary>
    /// Gets or sets the escape character of a LIKE pattern, written as <c>ESCAPE '\'</c>, or null for none: the wildcards after it in the pattern are matched as text
    /// </summary>
    public char? Escape { get; set; }

    /// <inheritdoc />
    void IQueryStub.AppendQueryStub(QueryBuildContext ctx)
    {
        if (PredicateType == PredicateType.Raw)
        {
            if (string.IsNullOrEmpty(Raw)) throw new InvalidOperationException("Raw predicate must have a non-empty Raw property");
            ctx.Sql.Append(Raw);
        }
        else if (Operator is PredicateOperator.In or PredicateOperator.NotIn
            && RightOperand is { OperandType: PredicateOperandType.Value } listOperand
            && listOperand.Value is not IQuery)
        {
            //leggo una sola volta i valori della lista: una stringa o un array di byte sono un valore singolo
            List<object?> values = listOperand.Value is IEnumerable enumerable and not string and not byte[]? enumerable.Cast<object?>().ToList() : [listOperand.Value];

            //scrivo una lista vuota come condizione sempre falsa (IN) o sempre vera (NOT IN), perché IN () non è SQL valido
            if (values.Count == 0)
            {
                ctx.Sql.Append(Operator == PredicateOperator.In ? "1 = 0" : "1 = 1");
                return;
            }

            //scrivo un parametro per ogni valore, e così com'è un valore che è un'espressione (ad esempio il cast di una colonna tipizzata)
            LeftOperand?.AppendTo(ctx);
            ctx.Sql.Append(' ').Append(ToOperatorText(Operator.Value)).Append(" (");
            for (int i = 0; i < values.Count; i++)
            {
                if (i > 0) ctx.Sql.Append(", ");
                if (values[i] is IQueryStub stub and not IQuery) stub.AppendQueryStub(ctx);
                else ctx.Sql.Append(ctx.AddParameter(values[i]));
            }
            ctx.Sql.Append(')');
        }
        else
        {
            LeftOperand?.AppendTo(ctx);

            //salto l'operando destro per IS NULL e IS NOT NULL, che sono operatori unari
            bool isUnary = Operator is PredicateOperator.IsNull or PredicateOperator.IsNotNull;

            if (Operator != null)
            {
                ctx.Sql.Append(' ').Append(ToOperatorText(Operator.Value));
                if (!isUnary) ctx.Sql.Append(' ');
            }

            if (!isUnary) RightOperand?.AppendTo(ctx);
            if (Escape != null) ctx.Sql.Append(" ESCAPE ").Append(ctx.Dialect.WrapValue(Escape.Value));
        }
    }

    /// <summary>
    /// Converts an operator enum value to its corresponding string representation for use in a query
    /// </summary>
    /// <param name="op">The operator enum value</param>
    /// <returns>The string representation of the operator</returns>
    /// <exception cref="InvalidOperationException">Thrown when an unsupported operator is encountered</exception>
    private static string ToOperatorText(Operator op)
    {
        return op switch
        {
            PredicateOperator.Equals => "=",
            PredicateOperator.NotEquals => "<>",
            PredicateOperator.GreaterThan => ">",
            PredicateOperator.LessThan => "<",
            PredicateOperator.GreaterThanOrEqual => ">=",
            PredicateOperator.LessThanOrEqual => "<=",
            PredicateOperator.In => "IN",
            PredicateOperator.NotIn => "NOT IN",
            PredicateOperator.Like => "LIKE",
            PredicateOperator.NotLike => "NOT LIKE",
            PredicateOperator.IsNull => "IS NULL",
            PredicateOperator.IsNotNull => "IS NOT NULL",
            _ => throw new InvalidOperationException($"Unsupported operator: {op}")
        };
    }
}