using Zenze.Queries.Statements;

namespace Zenze.Queries.Predicates;

/// <summary>
/// Represents something that can be added to a <see cref="PredicateCollection"/>: a condition of a WHERE, a HAVING or a JOIN, written by <see cref="IQueryStub.AppendQueryStub"/>.
/// A database-specific predicate implements it and is added through an extension method, as the expressions, columns and queries, which are not conditions, are not accepted
/// </summary>
public interface IPredicate : IQueryStub;
