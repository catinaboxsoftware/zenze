using Zenze.Queries.Statements;

namespace Zenze.Queries.Expressions;

/// <summary>
/// Represents raw SQL, written as-is
/// </summary>
/// <param name="sql">The raw SQL</param>
public class RawExpression(string sql) : IUntypedExpression
{
    /// <summary>
    /// Gets the raw SQL
    /// </summary>
    public string Sql { get; } = sql;

    /// <inheritdoc />
    void IQueryStub.AppendQueryStub(QueryBuildContext ctx) => ctx.Sql.Append(Sql);
}
