using System;
using System.Collections.Generic;
using System.Linq;
using Zenze.Queries.Modifiers;
using Zenze.Queries.Statements;

namespace Zenze.Providers.MySql.Indexes;

/// <summary>
/// Represents the index hints of a table, added to the table of a query
/// (e.g. <c>AddTableHint("o", IndexHint.Use("idx_user_id").ForJoin().Ignore("idx_total").ForOrderBy())</c>).
/// Start with <see cref="Use"/>, <see cref="Force"/> or <see cref="Ignore"/>: USE and FORCE cannot be combined,
/// while IGNORE can be added to either. Instances are immutable: every method returns a new hint.
/// They exist on MySQL and MariaDB only: any other dialect refuses them with <see cref="NotSupportedException"/>.
/// </summary>
public class IndexHint : ITableHint
{
    /// <summary>
    /// Initializes the hint with its clauses; hints are created only by Use, Force and Ignore
    /// </summary>
    private protected IndexHint(IReadOnlyList<IndexHintClause> clauses) => Clauses = clauses;

    /// <summary>
    /// Gets the clauses of the hint, in order
    /// </summary>
    public IReadOnlyList<IndexHintClause> Clauses { get; }

    /// <inheritdoc />
    /// <remarks>MySQL syntax: <c>USE|FORCE|IGNORE INDEX [FOR JOIN|ORDER BY|GROUP BY] (...)</c></remarks>
    public void Append(QueryBuildContext ctx)
    {
        if (ctx.Dialect is not MySqlDialect) throw new NotSupportedException($"{ctx.Dialect.GetType().Name} does not support index hints");
        foreach (IndexHintClause clause in Clauses)
        {
            ctx.Sql.Append(clause.Type switch
            {
                IndexHintType.Use => " USE INDEX",
                IndexHintType.Force => " FORCE INDEX",
                IndexHintType.Ignore => " IGNORE INDEX",
                _ => throw new ArgumentOutOfRangeException(nameof(clause), clause.Type, "Invalid index hint type")
            });
            ctx.Sql.Append(clause.Scope switch
            {
                IndexHintScope.All => "",
                IndexHintScope.Join => " FOR JOIN",
                IndexHintScope.OrderBy => " FOR ORDER BY",
                IndexHintScope.GroupBy => " FOR GROUP BY",
                _ => throw new ArgumentOutOfRangeException(nameof(clause), clause.Scope, "Invalid index hint scope")
            });
            ctx.Sql.Append(" (").Append(string.Join(", ", clause.IndexNames.Select(ctx.Dialect.WrapAlias))).Append(')');
        }
    }

    /// <summary>
    /// Suggests the indexes to use (MySQL: <c>USE INDEX (...)</c>); IGNORE clauses can be added with <c>.Ignore(...)</c>
    /// </summary>
    /// <param name="indexNames">The names of the indexes, at least one</param>
    /// <exception cref="ArgumentException">Thrown when no index name is given or a name is empty</exception>
    public static UseIndexHint Use(params string[] indexNames) => new([CreateClause(IndexHintType.Use, indexNames)]);

    /// <summary>
    /// Forces the use of the indexes (MySQL: <c>FORCE INDEX (...)</c>); IGNORE clauses can be added with <c>.Ignore(...)</c>
    /// </summary>
    /// <param name="indexNames">The names of the indexes, at least one</param>
    /// <exception cref="ArgumentException">Thrown when no index name is given or a name is empty</exception>
    public static ForceIndexHint Force(params string[] indexNames) => new([CreateClause(IndexHintType.Force, indexNames)]);

    /// <summary>
    /// Excludes the indexes (MySQL: <c>IGNORE INDEX (...)</c>)
    /// </summary>
    /// <param name="indexNames">The names of the indexes, at least one</param>
    /// <exception cref="ArgumentException">Thrown when no index name is given or a name is empty</exception>
    public static IgnoreIndexHint Ignore(params string[] indexNames) => new([CreateClause(IndexHintType.Ignore, indexNames)]);

    /// <summary>
    /// Creates a clause, checking the index names
    /// </summary>
    private protected static IndexHintClause CreateClause(IndexHintType type, string[] indexNames)
    {
        if (indexNames is null || indexNames.Length == 0 || indexNames.Any(String.IsNullOrWhiteSpace)) throw new ArgumentException("At least one index name is required, and index names cannot be empty", nameof(indexNames));
        return new(type, [.. indexNames]);
    }
}
