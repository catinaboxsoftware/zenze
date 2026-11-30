using System;
using System.Collections.Generic;
using System.Linq;

namespace Zenze.Queries.Indexes;

/// <summary>
/// Represents the index hints of a table, passed when the table is added to the query
/// (e.g. <c>From("orders", "o", IndexHint.Use("idx_user_id").ForJoin().Ignore("idx_total").ForOrderBy())</c>).
/// Start with <see cref="Use"/>, <see cref="Force"/> or <see cref="Ignore"/>: USE and FORCE cannot be combined,
/// while IGNORE can be added to either. Instances are immutable: every method returns a new hint.
/// Its syntax depends on the SQL dialect, and not every dialect supports it.
/// </summary>
public class IndexHint
{
    /// <summary>
    /// Initializes the hint with its clauses; hints are created only by Use, Force and Ignore
    /// </summary>
    private protected IndexHint(IReadOnlyList<IndexHintClause> clauses) => Clauses = clauses;

    /// <summary>
    /// Gets the clauses of the hint, in order
    /// </summary>
    public IReadOnlyList<IndexHintClause> Clauses { get; }

    /// <summary>
    /// Suggests the indexes to use (MySQL: <c>USE INDEX (...)</c>); IGNORE clauses can be added with <c>.Ignore(...)</c>
    /// </summary>
    /// <param name="indexNames">The names of the indexes, at least one</param>
    /// <exception cref="ArgumentException">Thrown when no index name is given or a name is empty</exception>
    public static UseIndexHint Use(params string[] indexNames) => new([Clause(IndexHintType.Use, indexNames)]);

    /// <summary>
    /// Forces the use of the indexes (MySQL: <c>FORCE INDEX (...)</c>); IGNORE clauses can be added with <c>.Ignore(...)</c>
    /// </summary>
    /// <param name="indexNames">The names of the indexes, at least one</param>
    /// <exception cref="ArgumentException">Thrown when no index name is given or a name is empty</exception>
    public static ForceIndexHint Force(params string[] indexNames) => new([Clause(IndexHintType.Force, indexNames)]);

    /// <summary>
    /// Excludes the indexes (MySQL: <c>IGNORE INDEX (...)</c>)
    /// </summary>
    /// <param name="indexNames">The names of the indexes, at least one</param>
    /// <exception cref="ArgumentException">Thrown when no index name is given or a name is empty</exception>
    public static IgnoreIndexHint Ignore(params string[] indexNames) => new([Clause(IndexHintType.Ignore, indexNames)]);

    /// <summary>
    /// Creates a clause, checking the index names
    /// </summary>
    private protected static IndexHintClause Clause(IndexHintType type, string[] indexNames)
    {
        if (indexNames is null || indexNames.Length == 0 || indexNames.Any(String.IsNullOrWhiteSpace)) throw new ArgumentException("At least one index name is required, and index names cannot be empty", nameof(indexNames));
        return new(type, [.. indexNames]);
    }
}
