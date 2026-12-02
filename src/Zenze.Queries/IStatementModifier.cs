namespace Zenze.Queries;

/// <summary>
/// Writes a database-specific modifier right after the keyword of an UPDATE or DELETE and its hints (e.g. <c>IGNORE</c> on MySQL, <c>OR IGNORE</c> on SQLite),
/// that makes the database skip the rows it would refuse; the provider package of the database defines the modifiers it supports
/// </summary>
public interface IStatementModifier
{
    /// <summary>
    /// Writes the modifier, followed by a space
    /// </summary>
    /// <param name="ctx">The build context</param>
    void Append(QueryBuildContext ctx);
}
