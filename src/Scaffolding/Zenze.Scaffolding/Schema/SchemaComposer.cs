using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Linq;

namespace Zenze.Scaffolding.Schema;

/// <summary>
/// The parts shared by the schema readers of the databases: the GUID columns check, the texts that may be empty and the composition of the tables from the rows read
/// </summary>
public static class SchemaComposer
{
    /// <summary>
    /// Gets the GUID column overrides belonging to one physical schema, removing their optional schema prefix
    /// </summary>
    /// <param name="guidColumns">The overrides as table.column or schema.table.column</param>
    /// <param name="database">The physical schema being read</param>
    /// <returns>The overrides relative to that schema</returns>
    /// <exception cref="ArgumentException">Thrown when an override has an invalid number of name components</exception>
    public static IReadOnlyList<string> GetGuidColumns(IEnumerable<string> guidColumns, string database)
    {
        List<string> selected = [];
        foreach (string guid in guidColumns)
        {
            string[] parts = guid.Split('.');
            if (parts.Length is not (2 or 3) || parts.Any(string.IsNullOrWhiteSpace))
            {
                throw new ArgumentException($"The GUID column {guid} must be written as [schema.]table.column", nameof(guidColumns));
            }
            if (parts.Length == 2)
            {
                selected.Add(guid);
            }
            else if (string.Equals(parts[0], database, StringComparison.Ordinal))
            {
                selected.Add(parts[1] + "." + parts[2]);
            }
        }
        return selected;
    }

    /// <summary>
    /// Checks that every column asked as GUID exists, since a wrong name would leave the column a string without any warning
    /// </summary>
    /// <param name="guidColumns">The columns asked as GUID, as <c>table.column</c></param>
    /// <param name="columns">The columns read, with their table</param>
    /// <param name="database">The database name, for the error message</param>
    /// <exception cref="InvalidOperationException">Thrown when a GUID column does not exist</exception>
    public static void CheckGuidColumns(IEnumerable<string> guidColumns, IReadOnlyList<(string Table, ColumnSchema Column)> columns, string database)
    {
        string? missing = guidColumns.FirstOrDefault(guid => !columns.Any(column => string.Equals($"{column.Table}.{column.Column.Name}", guid, StringComparison.OrdinalIgnoreCase)));
        if (missing != null) throw new InvalidOperationException($"The GUID column {missing} does not exist in {database}");
    }

    /// <summary>
    /// Reads a text that may be empty, such as a comment
    /// </summary>
    /// <param name="reader">The reader, positioned on the row</param>
    /// <param name="ordinal">The ordinal of the column</param>
    /// <returns>The text, or null when it is NULL or empty</returns>
    public static string? GetText(DbDataReader reader, int ordinal) => reader.IsDBNull(ordinal) || reader.GetString(ordinal).Length == 0 ? null : reader.GetString(ordinal);

    /// <summary>
    /// Creates the schema from the rows read from the catalog of the database: each table gets its columns, its primary key and its foreign keys, grouped by constraint
    /// </summary>
    /// <param name="database">The database (or schema) name</param>
    /// <param name="tables">The tables with their comment, ordered by name</param>
    /// <param name="columns">The columns with their table, in the order of each table</param>
    /// <param name="primaryKeys">The primary key columns with their table, in key order</param>
    /// <param name="foreignKeys">The foreign key columns with their table, constraint name and referenced table and column, in key order</param>
    /// <returns>The schema</returns>
    public static DatabaseSchema CreateSchema(string database, IReadOnlyList<(string Name, string? Comment)> tables, IReadOnlyList<(string Table, ColumnSchema Column)> columns, IReadOnlyList<(string Table, string Column)> primaryKeys, IReadOnlyList<(string Table, string Name, string Column, string ReferencedTable, string ReferencedColumn, string? ReferencedSchema)> foreignKeys)
    {
        List<TableSchema> schemaTables = [];
        foreach ((string name, string? comment) in tables)
        {
            List<ColumnSchema> tableColumns = [.. columns.Where(column => column.Table == name).Select(column => column.Column)];
            List<string> primaryKey = [.. primaryKeys.Where(key => key.Table == name).Select(key => key.Column)];
            List<ForeignKeySchema> tableForeignKeys = [.. foreignKeys.Where(key => key.Table == name).GroupBy(key => key.Name).Select(key => new ForeignKeySchema(key.Key, [.. key.Select(part => part.Column)], key.First().ReferencedTable, [.. key.Select(part => part.ReferencedColumn)], key.First().ReferencedSchema))];
            schemaTables.Add(new TableSchema(name, comment, tableColumns, primaryKey, tableForeignKeys));
        }
        return new DatabaseSchema(database, schemaTables);
    }
}
