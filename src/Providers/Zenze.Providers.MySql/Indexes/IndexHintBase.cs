using System;
using System.Collections.Generic;
using System.Linq;

namespace Zenze.Providers.MySql.Indexes;

/// <summary>
/// Provides the base class of the index hint chains: the methods return the concrete type, so the chain keeps its own methods
/// </summary>
/// <typeparam name="TSelf">The concrete hint type</typeparam>
public abstract class IndexHintBase<TSelf> : IndexHint
    where TSelf : IndexHintBase<TSelf>
{
    /// <summary>
    /// Initializes the hint with its clauses
    /// </summary>
    private protected IndexHintBase(IReadOnlyList<IndexHintClause> clauses) : base(clauses) { }

    /// <summary>
    /// Creates a hint of the concrete type with the given clauses
    /// </summary>
    private protected abstract TSelf CreateWithClauses(IReadOnlyList<IndexHintClause> clauses);

    /// <summary>
    /// Adds a clause
    /// </summary>
    private protected TSelf Add(IndexHintType type, string[] indexNames) => CreateWithClauses([.. Clauses, CreateClause(type, indexNames)]);

    /// <summary>
    /// Excludes the indexes (MySQL: <c>IGNORE INDEX (...)</c>)
    /// </summary>
    /// <param name="indexNames">The names of the indexes, at least one</param>
    /// <returns>A new hint</returns>
    /// <exception cref="ArgumentException">Thrown when no index name is given or a name is empty</exception>
    public new TSelf Ignore(params string[] indexNames) => Add(IndexHintType.Ignore, indexNames);

    /// <summary>
    /// Applies the last clause only to row lookup and joins (MySQL: <c>FOR JOIN</c>)
    /// </summary>
    /// <returns>A new hint</returns>
    public TSelf ForJoin() => CreateWithLastScope(IndexHintScope.Join);

    /// <summary>
    /// Applies the last clause only to sorting (MySQL: <c>FOR ORDER BY</c>)
    /// </summary>
    /// <returns>A new hint</returns>
    public TSelf ForOrderBy() => CreateWithLastScope(IndexHintScope.OrderBy);

    /// <summary>
    /// Applies the last clause only to grouping (MySQL: <c>FOR GROUP BY</c>)
    /// </summary>
    /// <returns>A new hint</returns>
    public TSelf ForGroupBy() => CreateWithLastScope(IndexHintScope.GroupBy);

    /// <summary>
    /// Sets the scope of the last clause
    /// </summary>
    private TSelf CreateWithLastScope(IndexHintScope scope) => CreateWithClauses([.. Clauses.Take(Clauses.Count - 1), Clauses[^1] with { Scope = scope }]);
}
