using System.Collections.Generic;

namespace Zenze.Providers.MySql.Indexes;

/// <summary>
/// Represents index hints made only of IGNORE INDEX clauses
/// </summary>
public sealed class IgnoreIndexHint : IndexHintBase<IgnoreIndexHint>
{
    /// <summary>
    /// Initializes the hint with its clauses
    /// </summary>
    internal IgnoreIndexHint(IReadOnlyList<IndexHintClause> clauses) : base(clauses) { }

    /// <inheritdoc />
    private protected override IgnoreIndexHint CreateWithClauses(IReadOnlyList<IndexHintClause> clauses) => new(clauses);
}
