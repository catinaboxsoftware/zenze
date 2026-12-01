namespace Zenze.Queries.Expressions;

/// <summary>
/// Writes a column value with the database conversion required by the dialect
/// </summary>
/// <param name="expression">The converted value to write</param>
/// <param name="dbTypeName">The database type, without its schema</param>
/// <param name="dbTypeOwnerSchema">The schema of the database type, or null for none</param>
internal sealed class DbValueExpression(ISqlExpression expression, string dbTypeName, string? dbTypeOwnerSchema) : IUntypedExpression
{
    /// <inheritdoc />
    void IQueryStub.AppendQueryStub(QueryBuildContext ctx) => ctx.Dialect.AppendDbValue(ctx, expression, dbTypeName, dbTypeOwnerSchema);
}
