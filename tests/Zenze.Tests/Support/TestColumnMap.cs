using System;
using Zenze.Queries;
using Zenze.Queries.Dialects;
using Zenze.Queries.Mapping;

namespace Zenze.Tests.Support;

/// <summary>
/// A minimal <see cref="IColumnMap"/> for tests, without a .NET type, qualified with the alias (or name) of its table
/// </summary>
/// <param name="table">The table the column belongs to</param>
/// <param name="name">The column name</param>
public sealed class TestColumnMap(ITableMap table, string name) : IUntypedColumnMap
{
    /// <inheritdoc />
    public ITableMap OwningTable { get; } = table;
    /// <inheritdoc />
    public string Name { get; } = name;
    /// <inheritdoc />
    public Type Type { get; } = typeof(object);

    /// <inheritdoc />
    public string GetFullColumnName(SqlDialectBase dialect) => dialect.WrapColumnName($"{OwningTable.ReferenceName}.{Name}");

    /// <inheritdoc />
    void IQueryStub.AppendQueryStub(QueryBuildContext ctx) => ctx.Sql.Append(GetFullColumnName(ctx.Dialect));
}
