using Zenze.Queries.Expressions;

namespace Zenze.Queries.Mapping;

/// <summary>
/// A value cast to the type of a column, for the databases that do not convert a text parameter to it (e.g. PostgreSQL enumerations, json, jsonb):
/// <c>CAST(@p0 AS status)</c>, with the schema of the table map before the type when the type belongs to the schema of the table
/// </summary>
/// <param name="value">The value, a parameter or an expression</param>
/// <param name="table">The table map of the column</param>
/// <param name="typeName">The type name, as written in SQL</param>
/// <param name="isTypeInTableSchema">Whether the type belongs to the schema of the table, so that it follows the schema of the map</param>
internal sealed class ColumnCastExpression(ISqlExpression value, ITableMap table, string typeName, bool isTypeInTableSchema) : IUntypedExpression
{
    /// <inheritdoc />
    void IQueryStub.AppendQueryStub(QueryBuildContext ctx)
    {
        ctx.Sql.Append("CAST(");
        value.AppendQueryStub(ctx);
        ctx.Sql.Append(" AS ");
        if (isTypeInTableSchema && table.Schema != null) ctx.Sql.Append(ctx.Dialect.WrapTableName(table.Schema)).Append('.');
        ctx.Sql.Append(typeName).Append(')');
    }
}
