using Zenze.Queries.Statements;

namespace Zenze.Queries.Modifiers;

/// <summary>
/// Writes a database-specific clause right after a table of a query, after its name and alias (e.g. <c>FORCE INDEX (idx_email)</c> on MySQL);
/// the provider package of the database defines the hints it supports, and a query takes them with <c>AddTableHint</c>
/// </summary>
public interface ITableHint
{
    /// <summary>
    /// Writes the clause, starting with a space
    /// </summary>
    /// <param name="ctx">The build context</param>
    void Append(QueryBuildContext ctx);
}
