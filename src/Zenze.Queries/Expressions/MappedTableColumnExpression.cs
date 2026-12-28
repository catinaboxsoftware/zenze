using System;
using Zenze.Queries.Mapping;
using Zenze.Queries.Statements;

namespace Zenze.Queries.Expressions;

/// <summary>
/// Represents a column of a mapped table given by name, qualified with the alias or the qualified name of the table only when the query is built, unless it is already qualified
/// </summary>
/// <param name="table">The mapped table</param>
/// <param name="column">The column name, optionally qualified</param>
internal sealed class MappedTableColumnExpression(TableMapBase table, string column) : IUntypedExpression
{
    /// <inheritdoc />
    void IQueryStub.AppendQueryStub(QueryBuildContext ctx) => ctx.Sql.Append(ctx.Dialect.WrapColumnName(column.Contains('.') ? column : $"{(String.IsNullOrWhiteSpace(table.GetAlias()) ? table.QualifiedName : table.GetAlias())}.{column}"));
}
