using System;
using System.Collections.Generic;

namespace Zenze.Providers.MySql.Indexes;

/// <summary>
/// Represents index hints starting with USE INDEX: more USE clauses (e.g. with different scopes) and IGNORE clauses can be added
/// </summary>
public sealed class UseIndexHint : IndexHintBase<UseIndexHint>
{
    /// <summary>
    /// Initializes the hint with its clauses
    /// </summary>
    internal UseIndexHint(IReadOnlyList<IndexHintClause> clauses) : base(clauses) { }

    /// <inheritdoc />
    private protected override UseIndexHint CreateWithClauses(IReadOnlyList<IndexHintClause> clauses) => new(clauses);

    /// <summary>
    /// Adds a USE INDEX clause (e.g. with a different scope: <c>IndexHint.Use("a").ForJoin().Use("b").ForOrderBy()</c>)
    /// </summary>
    /// <param name="indexNames">The names of the indexes, at least one</param>
    /// <returns>A new hint</returns>
    /// <exception cref="ArgumentException">Thrown when no index name is given or a name is empty</exception>
    public new UseIndexHint Use(params string[] indexNames) => Add(IndexHintType.Use, indexNames);
}
