using System;
using System.Collections.Generic;

namespace Zenze.Providers.MySql.Indexes;

/// <summary>
/// Represents index hints starting with FORCE INDEX: more FORCE clauses (e.g. with different scopes) and IGNORE clauses can be added
/// </summary>
public sealed class ForceIndexHint : IndexHintBase<ForceIndexHint>
{
    /// <summary>
    /// Initializes the hint with its clauses
    /// </summary>
    internal ForceIndexHint(IReadOnlyList<IndexHintClause> clauses) : base(clauses) { }

    /// <inheritdoc />
    private protected override ForceIndexHint CreateWithClauses(IReadOnlyList<IndexHintClause> clauses) => new(clauses);

    /// <summary>
    /// Adds a FORCE INDEX clause (e.g. with a different scope: <c>IndexHint.Force("a").ForJoin().Force("b").ForOrderBy()</c>)
    /// </summary>
    /// <param name="indexNames">The names of the indexes, at least one</param>
    /// <returns>A new hint</returns>
    /// <exception cref="ArgumentException">Thrown when no index name is given or a name is empty</exception>
    public new ForceIndexHint Force(params string[] indexNames) => Add(IndexHintType.Force, indexNames);
}
