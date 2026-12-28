using System;
using Zenze.Queries.Expressions;

namespace Zenze.Queries.Mapping;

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
public sealed class ColumnMap<T>(TableMapBase owningTable, string name, Func<T, object?>? toDbValue = null, string? dbTypeName = null, string? dbTypeOwnerSchema = null, bool isPrimaryKey = false, bool isGenerated = false, bool isAutoIncrement = false, bool isSetOnInsert = false, bool isUpdatedOnUpdate = false, bool isConcurrencyToken = false) : ColumnMapBase(owningTable, name, isPrimaryKey, isGenerated, isAutoIncrement, isSetOnInsert, isUpdatedOnUpdate, isConcurrencyToken), ITypedExpression<T>
{
    /// <inheritdoc />
    /// <remarks>NULL is written as it is, also for the columns with a conversion or a cast</remarks>
    public object? GetDbValue(T value)
    {
        if (value is null) return null;
        object? dbValue = toDbValue != null ? toDbValue(value) : value;
        return dbTypeName == null ? dbValue : new DbValueExpression(SqlExpression.ToArgument(dbValue), dbTypeName, dbTypeOwnerSchema ?? OwningTable.GetSchema());
    }
}
