namespace Zenze.Queries.Statements;

/// <summary>
/// Represents a query stub that can be used to generate query parts
/// </summary>
public interface IQueryStub
{
    /// <summary>
    /// Writes the query stub into the build context
    /// </summary>
    /// <param name="ctx">The build context holding the dialect, the SQL text and the parameters</param>
    void AppendQueryStub(QueryBuildContext ctx);
}
