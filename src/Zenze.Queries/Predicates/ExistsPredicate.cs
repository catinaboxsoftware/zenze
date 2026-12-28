using Zenze.Queries.Statements;

namespace Zenze.Queries.Predicates;

/// <summary>
/// Represents an EXISTS / NOT EXISTS predicate on a subquery
/// </summary>
/// <param name="query">The subquery</param>
/// <param name="negated">Whether the predicate is NOT EXISTS</param>
internal class ExistsPredicate(IQuery query, bool negated = false) : IPredicate
{
    /// <summary>
    /// Gets the subquery
    /// </summary>
    public IQuery Query { get; } = query;

    /// <summary>
    /// Gets whether the predicate is NOT EXISTS
    /// </summary>
    public bool Negated { get; } = negated;

    /// <inheritdoc />
    void IQueryStub.AppendQueryStub(QueryBuildContext ctx)
    {
        ctx.Sql.Append(Negated ? "NOT EXISTS (" : "EXISTS (");
        Query.AppendQueryStub(ctx);
        ctx.Sql.Append(')');
    }
}
