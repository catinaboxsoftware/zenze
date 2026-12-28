using Zenze.Queries.Statements;

namespace Zenze.Queries.Expressions;

/// <summary>
/// Represents a column by name, optionally qualified (e.g. "o.total"). A mapped column is already an expression and needs no wrapping.
/// </summary>
/// <param name="columnName">The column name, optionally qualified</param>
public class ColumnExpression(string columnName) : IUntypedExpression
{
    /// <summary>
    /// Gets the column name
    /// </summary>
    public string ColumnName { get; } = columnName;

    /// <inheritdoc />
    void IQueryStub.AppendQueryStub(QueryBuildContext ctx) => ctx.Sql.Append(ctx.Dialect.WrapColumnName(ColumnName));
}
