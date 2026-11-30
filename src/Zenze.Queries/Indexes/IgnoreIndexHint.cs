using System.Collections.Generic;

namespace Zenze.Queries.Indexes;

/// <summary>
/// Index hints made only of IGNORE INDEX clauses
/// </summary>
public sealed class IgnoreIndexHint : IndexHintBase<IgnoreIndexHint>
{
    /// <summary>
    /// Initializes the hint with its clauses
    /// </summary>
    internal IgnoreIndexHint(IReadOnlyList<IndexHintClause> clauses) : base(clauses) { }

    /// <inheritdoc />
    private protected override IgnoreIndexHint With(IReadOnlyList<IndexHintClause> clauses) => new(clauses);
}
