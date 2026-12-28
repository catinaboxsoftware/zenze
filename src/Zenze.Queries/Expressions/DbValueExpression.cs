using Zenze.Queries.Statements;

namespace Zenze.Queries.Expressions;

/// <summary>
/// Writes a column value with the database conversion required by the dialect
/// </summary>
/// <param name="expression">The converted value to write</param>
/// <param name="dbTypeName">The database type, without its schema</param>
/// <param name="dbTypeOwnerSchema">The schema of the database type, or null or empty for none</param>
internal sealed class DbValueExpression(ISqlExpression expression, string dbTypeName, string? dbTypeOwnerSchema) : IUntypedExpression
{
    /// <summary>
    /// Gets the converted value to write
    /// </summary>
    public ISqlExpression Expression { get; } = expression;

    /// <summary>
    /// Gets the database type, without its schema
    /// </summary>
    public string DbTypeName { get; } = dbTypeName;

    /// <summary>
    /// Gets the schema of the database type, or null or empty for none
    /// </summary>
    public string? DbTypeOwnerSchema { get; } = dbTypeOwnerSchema;

    /// <inheritdoc />
    void IQueryStub.AppendQueryStub(QueryBuildContext ctx) => ctx.Dialect.AppendDbValue(ctx, Expression, DbTypeName, DbTypeOwnerSchema);
}
