using System;
using System.Collections.Generic;

namespace Zenze.Scaffolding.Schema;

/// <summary>
/// Represents a column of a table
/// </summary>
/// <param name="Name">The column name</param>
/// <param name="DatabaseType">The full type as declared in the database (e.g. <c>varchar(50)</c>, <c>int unsigned</c>)</param>
/// <param name="ClrType">The .NET type of the values, without nullability (e.g. <see cref="int"/> also for a nullable column)</param>
/// <param name="IsNullable">Whether the column accepts NULL</param>
/// <param name="IsAutoIncrement">Whether the column is an auto-increment key, whose value the database generates on insert (not a column with a default such as CURRENT_TIMESTAMP)</param>
/// <param name="IsGenerated">Whether the value is computed by the database from other columns (a generated column), so it is never inserted nor updated</param>
/// <param name="Comment">The column comment, or null if empty</param>
/// <param name="EnumValues">The allowed values of an enumeration column (e.g. MySQL ENUM), in declaration order; empty for other columns</param>
/// <param name="IsUpdatedOnUpdate">Whether the database can change the value during an update (e.g. MySQL <c>ON UPDATE CURRENT_TIMESTAMP</c>)</param>
/// <param name="DbTypeName">The database type name without its schema, including any array suffix, used when the dialect requires an explicit conversion; null when no type metadata is needed</param>
/// <param name="DbTypeOwnerSchema">The fixed schema of the database type, resolved as the ones of the tables, null to follow the schema of the table map, or empty when the name of the type is already complete and must not change</param>
/// <param name="IsTextGuid">Whether the column stores GUIDs as text (MySQL and MariaDB <c>char(36)</c> and <c>uuid</c>), which a driver may return as a <see cref="Guid"/> or as text: the generated code writes them as text and reads both, so they work with any GUID setting of the connection</param>
/// <param name="IsSetOnInsert">Whether the database can supply a value when the column is omitted on insert</param>
/// <param name="IsConcurrencyToken">Whether the crudder uses the column to refuse the update and the delete of a row changed after it was read: a SQL Server <c>rowversion</c>, or a column chosen with <see cref="ConcurrencyColumns"/></param>
/// <param name="JsonType">The C# name of the type the JSON text of the column is read and written as, chosen with <see cref="JsonColumns"/>, or null for the text itself</param>
public sealed record ColumnSchema(string Name, string DatabaseType, Type ClrType, bool IsNullable, bool IsAutoIncrement, bool IsGenerated, string? Comment, IReadOnlyList<string> EnumValues, bool IsUpdatedOnUpdate = false, string? DbTypeName = null, string? DbTypeOwnerSchema = null, bool IsTextGuid = false, bool IsSetOnInsert = false, bool IsConcurrencyToken = false, string? JsonType = null);
