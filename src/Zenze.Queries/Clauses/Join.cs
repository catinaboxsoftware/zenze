using System;
using Zenze.Queries.Predicates;
using Zenze.Queries.Statements;
using Zenze.Queries.Tables;

namespace Zenze.Queries.Clauses;

/// <summary>
/// Represents a JOIN clause: the join type, the joined table and the ON condition
/// </summary>
internal class Join : IQueryStub
{
    /// <summary>
    /// Gets or sets the type of join
    /// </summary>
    public JoinType JoinType { get; set; }

    /// <summary>
    /// Gets or sets the joined table
    /// </summary>
    public required Table Table { get; set; }

    /// <summary>
    /// Gets or sets the join condition (ON clause), or null for a CROSS JOIN
    /// </summary>
    public IPredicate? Condition { get; set; }

    /// <inheritdoc />
    void IQueryStub.AppendQueryStub(QueryBuildContext ctx)
    {
        ctx.Sql.Append(' ').Append(ctx.Dialect.GetJoinKeyword(JoinType)).Append(' ');
        Table.AppendTo(ctx);
        if (JoinType == JoinType.Cross)
        {
            if (Condition != null) throw new InvalidOperationException("A CROSS JOIN has no condition");
            return;
        }
        if (Condition == null) throw new InvalidOperationException($"A {JoinType} join must have a condition");
        ctx.Sql.Append(" ON ");
        Condition.AppendQueryStub(ctx);
    }
}
