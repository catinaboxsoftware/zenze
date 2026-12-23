using System;
using Zenze.Queries.Dialects;
using Zenze.Queries.Expressions;

namespace Zenze.Queries.Mapping;

/// <summary>
/// Represents a mapping of a column in the database, including its name and the table it belongs to.
/// A mapped column is an SQL expression, so it can be used wherever an <see cref="ISqlExpression"/> is accepted.
/// It is a class and not an interface, so that a member added later reaches every column without changing it; <see cref="ColumnMap{T}"/> is the typed column the scaffold generates
/// </summary>
/// <param name="owningTable">The table map of the column</param>
/// <param name="name">The column name, as in the database</param>
/// <param name="isPrimaryKey">Whether the column belongs to the primary key</param>
/// <param name="isGenerated">Whether the column is computed and cannot be assigned explicitly</param>
/// <param name="isAutoIncrement">Whether the database generates an incremental number on insert</param>
/// <param name="isSetOnInsert">Whether the database can assign a default value on insert</param>
/// <param name="isUpdatedOnUpdate">Whether the database can assign a value on update</param>
/// <param name="isConcurrencyToken">Whether the crudders use the column to refuse the update and the delete of a row changed after it was read</param>
public abstract class ColumnMap(TableMapBase owningTable, string name, bool isPrimaryKey = false, bool isGenerated = false, bool isAutoIncrement = false, bool isSetOnInsert = false, bool isUpdatedOnUpdate = false, bool isConcurrencyToken = false) : ISqlExpression
{
    /// <summary>
    /// Gets the table that this column belongs to
    /// </summary>
    public TableMapBase OwningTable { get; } = owningTable;

    /// <summary>
    /// Gets the name of the column in the database
    /// </summary>
    public string Name { get; } = name;

    /// <summary>
    /// Gets whether the column belongs to the primary key
    /// </summary>
    public bool IsPrimaryKey { get; } = isPrimaryKey;

    /// <summary>
    /// Gets whether the column is computed by the database and cannot be assigned explicitly
    /// </summary>
    public bool IsGenerated { get; } = isGenerated;

    /// <summary>
    /// Gets whether the database assigns an incremental number when the column is omitted on insert
    /// </summary>
    public bool IsAutoIncrement { get; } = isAutoIncrement;

    /// <summary>
    /// Gets whether the database can assign the column value on insert, including defaults and generated values
    /// </summary>
    public bool IsSetOnInsert { get; } = isSetOnInsert || isAutoIncrement || isGenerated;

    /// <summary>
    /// Gets whether the database can change the column on update, including calculations and ON UPDATE clauses
    /// </summary>
    public bool IsUpdatedOnUpdate { get; } = isUpdatedOnUpdate || isGenerated;

    /// <summary>
    /// Gets whether the column changes at every update of the row, so that the crudders use it to refuse the update and the delete of a row changed by someone else after it was read
    /// </summary>
    public bool IsConcurrencyToken { get; } = isConcurrencyToken;

    /// <summary>
    /// Gets the full column name, including the table name (or alias, if set)
    /// </summary>
    /// <param name="dialect">The SQL dialect to use for formatting the column name</param>
    /// <returns>The full column name, including the table name or alias</returns>
    public string GetFullColumnName(SqlDialectBase dialect) => dialect.WrapColumnName(OwningTable.ReferenceName, Name);

    /// <inheritdoc />
    void IQueryStub.AppendQueryStub(QueryBuildContext ctx) => ctx.Sql.Append(GetFullColumnName(ctx.Dialect));
}

/// <summary>
/// Represents a typed column of a table map, as the scaffold generates it: the conditions, the SET of an UPDATE and the values of an INSERT on it accept only values of
/// its .NET type, so a value of another type is a compile error, and write them as the database stores them, with the conversion of the column
/// (e.g. an enumeration as its text, a GUID as text, a cast to a PostgreSQL enumeration)
/// </summary>
/// <typeparam name="T">The .NET type of the values, nullable when the column accepts NULL (e.g. <c>int?</c>)</typeparam>
/// <param name="owningTable">The table map of the column</param>
/// <param name="name">The column name, as in the database</param>
/// <param name="toDbValue">Converts a value to the value stored in the database, or null to write the values as they are</param>
/// <param name="dbTypeName">The database type name without its schema, including any array suffix, used when the dialect requires an explicit conversion, or null</param>
/// <param name="dbTypeOwnerSchema">The fixed schema of the database type, null to follow the schema of the table map, or empty when the name of the type is already complete</param>
/// <param name="isPrimaryKey">Whether the column belongs to the primary key</param>
/// <param name="isGenerated">Whether the column is computed and cannot be assigned explicitly</param>
/// <param name="isAutoIncrement">Whether the database generates an incremental number on insert</param>
/// <param name="isSetOnInsert">Whether the database can assign a default value on insert</param>
/// <param name="isUpdatedOnUpdate">Whether the database can assign a value on update</param>
/// <param name="isConcurrencyToken">Whether the crudders use the column to refuse the update and the delete of a row changed after it was read</param>
public sealed class ColumnMap<T>(TableMapBase owningTable, string name, Func<T, object?>? toDbValue = null, string? dbTypeName = null, string? dbTypeOwnerSchema = null, bool isPrimaryKey = false, bool isGenerated = false, bool isAutoIncrement = false, bool isSetOnInsert = false, bool isUpdatedOnUpdate = false, bool isConcurrencyToken = false) : ColumnMap(owningTable, name, isPrimaryKey, isGenerated, isAutoIncrement, isSetOnInsert, isUpdatedOnUpdate, isConcurrencyToken), ITypedExpression<T>
{
    /// <inheritdoc />
    /// <remarks>NULL is written as it is, also for the columns with a conversion or a cast</remarks>
    public object? GetDbValue(T value)
    {
        if (value is null) return null;
        object? dbValue = toDbValue != null ? toDbValue(value) : value;
        return dbTypeName == null ? dbValue : new DbValueExpression(SqlExpression.ConvertToArgument(dbValue), dbTypeName, dbTypeOwnerSchema ?? OwningTable.GetSchema());
    }
}
