using System;
using Zenze.Queries.Dialects;

namespace Zenze.Queries.Mapping;

/// <summary>
/// A mapped column seen without its .NET type, for the code that works on any column of a map (e.g. <see cref="ITableMap.Columns"/> or the changes given to a hook):
/// it is written as the column, and takes values of any type, written as they are, without the conversion of a typed column
/// </summary>
/// <param name="column">The mapped column</param>
internal sealed class UntypedColumnMap(IColumnMap column) : IUntypedColumnMap
{
    /// <inheritdoc />
    public ITableMap OwningTable => column.OwningTable;

    /// <inheritdoc />
    public string Name => column.Name;

    /// <inheritdoc />
    public Type Type => column.Type;

    /// <inheritdoc />
    public string GetFullColumnName(SqlDialectBase dialect) => column.GetFullColumnName(dialect);

    /// <inheritdoc />
    void IQueryStub.AppendQueryStub(QueryBuildContext ctx) => column.AppendQueryStub(ctx);
}
