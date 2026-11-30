using System;
using System.Collections.Generic;

namespace Zenze.Scaffolding.Schema;

/// <summary>
/// A column of a table
/// </summary>
/// <param name="Name">The column name</param>
/// <param name="DatabaseType">The full type as declared in the database (e.g. <c>varchar(50)</c>, <c>int unsigned</c>)</param>
/// <param name="ClrType">The .NET type of the values, without nullability (e.g. <see cref="int"/> also for a nullable column)</param>
/// <param name="IsNullable">Whether the column accepts NULL</param>
/// <param name="IsAutoIncrement">Whether the column is an auto-increment key, whose value the database generates on insert (not a column with a default such as CURRENT_TIMESTAMP)</param>
/// <param name="IsGenerated">Whether the value is computed by the database from other columns (a generated column), so it is never inserted nor updated</param>
/// <param name="Comment">The column comment, or null if empty</param>
/// <param name="EnumValues">The allowed values of an enumeration column (e.g. MySQL ENUM), in declaration order; empty for other columns</param>
/// <param name="IsUpdatedByDatabase">Whether the database changes the value on every update of the row (e.g. MySQL <c>ON UPDATE CURRENT_TIMESTAMP</c>)</param>
/// <param name="CastTypeName">The type the values written to the column are cast to, when the database does not convert the parameter by itself (e.g. PostgreSQL enumerations, json, jsonb and xml, which refuse a text parameter); null otherwise</param>
/// <param name="IsCastTypeInTableSchema">Whether the cast type belongs to the schema of the table (e.g. an enumeration created with the table), so that it follows the schema of the table map at runtime</param>
/// <param name="IsTextGuid">Whether the column stores GUIDs as text (MySQL and MariaDB <c>char(36)</c> and <c>uuid</c>), which a driver may return as a <see cref="Guid"/> or as text: the generated code writes them as text and reads both, so they work with any GUID setting of the connection</param>
public sealed record ColumnSchema(string Name, string DatabaseType, Type ClrType, bool IsNullable, bool IsAutoIncrement, bool IsGenerated, string? Comment, IReadOnlyList<string> EnumValues, bool IsUpdatedByDatabase = false, string? CastTypeName = null, bool IsCastTypeInTableSchema = false, bool IsTextGuid = false);
