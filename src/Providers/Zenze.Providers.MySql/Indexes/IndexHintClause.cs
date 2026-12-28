using System.Collections.Generic;

namespace Zenze.Providers.MySql.Indexes;

/// <summary>
/// Represents a single index hint clause (e.g. <c>USE INDEX FOR JOIN (idx_user_id)</c>), as written by the SQL dialect
/// </summary>
/// <param name="Type">The type of hint</param>
/// <param name="IndexNames">The names of the indexes</param>
public sealed record IndexHintClause(IndexHintType Type, IReadOnlyList<string> IndexNames)
{
    /// <summary>
    /// Gets the part of the query the hint applies to
    /// </summary>
    public IndexHintScope Scope { get; init; } = IndexHintScope.All;
}
