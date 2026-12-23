using System.Collections.Generic;

namespace Zenze.Scaffolding.Schema;

/// <summary>
/// Represents a table or a view of the database
/// </summary>
/// <param name="Name">The table name</param>
/// <param name="Comment">The table comment, or null if empty</param>
/// <param name="Columns">The columns, in the table order</param>
/// <param name="PrimaryKey">The names of the primary key columns, in key order; empty if the table has no primary key, which the generator refuses</param>
/// <param name="ForeignKeys">The foreign keys of the table, ordered by name</param>
/// <param name="Schema">The owning schema of an additional model, or null for the root database schema</param>
/// <param name="HasTriggers">Whether the table has triggers, read on the databases where they change how the rows are read back and counted (SQL Server)</param>
/// <param name="IsView">Whether it is a view, which has no primary key and is only read</param>
public sealed record TableSchema(string Name, string? Comment, IReadOnlyList<ColumnSchema> Columns, IReadOnlyList<string> PrimaryKey, IReadOnlyList<ForeignKeySchema> ForeignKeys, string? Schema = null, bool HasTriggers = false, bool IsView = false);
