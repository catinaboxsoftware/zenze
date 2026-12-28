using Zenze.Queries.Predicates;
using Zenze.Queries.Statements;

namespace Zenze.Tests.Support;

/// <summary>
/// Represents a custom predicate, as a provider writes for its database, to check that anything that implements <see cref="IPredicate"/> can be added to a collection
/// </summary>
public sealed class AlwaysTruePredicate : IPredicate
{
    /// <inheritdoc />
    void IQueryStub.AppendQueryStub(QueryBuildContext ctx) => ctx.Sql.Append("1 = 1");
}
