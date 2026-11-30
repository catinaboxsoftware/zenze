using System;
using Zenze.Queries.Dialects;
using Zenze.Queries.Expressions;

namespace Zenze.Queries.Mapping;

/// <summary>
/// A mapped column, declared by a generated table map; it is written qualified with the alias of its table or, without alias, with the table name
/// </summary>
/// <param name="owningTable">The table the column belongs to</param>
/// <param name="name">The column name in the database</param>
/// <param name="type">The .NET type of the values of the column</param>
public sealed class ColumnMap(ITableMap owningTable, string name, Type type) : IUntypedColumnMap
{
    /// <inheritdoc />
    public ITableMap OwningTable { get; } = owningTable;

    /// <inheritdoc />
    public string Name { get; } = name;

    /// <inheritdoc />
    public Type Type { get; } = type;

    /// <inheritdoc />
    public string GetFullColumnName(SqlDialectBase dialect) => dialect.WrapColumnName(OwningTable.ReferenceName, Name);

    /// <inheritdoc />
    void IQueryStub.AppendQueryStub(QueryBuildContext ctx) => ctx.Sql.Append(GetFullColumnName(ctx.Dialect));
}

/// <summary>
/// A typed column of a table map, as the scaffold generates it: the conditions, the SET of an UPDATE and the values of an INSERT on it accept only values of
/// its .NET type, so a value of another type is a compile error, and write them as the database stores them, with the conversion of the column
/// (e.g. an enumeration as its text, a GUID as text, a cast to a PostgreSQL enumeration)
/// </summary>
/// <typeparam name="T">The .NET type of the values, nullable when the column accepts NULL (e.g. <c>int?</c>)</typeparam>
/// <param name="owningTable">The table map of the column</param>
/// <param name="name">The column name, as in the database</param>
/// <param name="toDbValue">Converts a value to the value stored in the database, or null to write the values as they are</param>
/// <param name="castTypeName">The type the values are cast to, for the databases that do not convert a text parameter to it (e.g. a PostgreSQL enumeration), or null</param>
/// <param name="isCastTypeInTableSchema">Whether the cast type belongs to the schema of the table, so that it follows the schema of the map</param>
public sealed class ColumnMap<T>(ITableMap owningTable, string name, Func<T, object?>? toDbValue = null, string? castTypeName = null, bool isCastTypeInTableSchema = false) : IColumnMap, ITypedExpression<T>
{
    /// <inheritdoc />
    public ITableMap OwningTable { get; } = owningTable;

    /// <inheritdoc />
    public string Name { get; } = name;

    /// <inheritdoc />
    /// <remarks>The type of the values without nullability (e.g. <c>int</c> for <c>ColumnMap&lt;int?&gt;</c>)</remarks>
    public Type Type { get; } = Nullable.GetUnderlyingType(typeof(T)) ?? typeof(T);

    /// <inheritdoc />
    public string GetFullColumnName(SqlDialectBase dialect) => dialect.WrapColumnName(OwningTable.ReferenceName, Name);

    /// <inheritdoc />
    void IQueryStub.AppendQueryStub(QueryBuildContext ctx) => ctx.Sql.Append(GetFullColumnName(ctx.Dialect));

    /// <inheritdoc />
    /// <remarks>NULL is written as it is, also for the columns with a conversion or a cast</remarks>
    public object? GetDbValue(T value)
    {
        if (value is null) return null;
        object? dbValue = toDbValue != null ? toDbValue(value) : value;
        return castTypeName == null ? dbValue : new ColumnCastExpression(SqlExpression.Arg(dbValue), OwningTable, castTypeName, isCastTypeInTableSchema);
    }
}
