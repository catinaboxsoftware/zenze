using System.Collections.Generic;

namespace Zenze.Scaffolding.Schema;

/// <summary>
/// Represents a foreign key of a table, from which the code generator derives the methods that read related rows
/// </summary>
/// <param name="Name">The constraint name</param>
/// <param name="Columns">The columns of the table, in key order</param>
/// <param name="ReferencedTable">The referenced table</param>
/// <param name="ReferencedColumns">The referenced columns, in the order of <paramref name="Columns"/></param>
/// <param name="ReferencedSchema">The referenced schema, or null for the schema of the source table</param>
public sealed record ForeignKeySchema(string Name, IReadOnlyList<string> Columns, string ReferencedTable, IReadOnlyList<string> ReferencedColumns, string? ReferencedSchema = null);
