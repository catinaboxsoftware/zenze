using System;
using System.Collections.Generic;
using System.Linq;

namespace Zenze.Scaffolding.Schema;

/// <summary>
/// Marks the columns the crudders use to refuse the update and the delete of a row changed after it was read. A SQL Server <c>rowversion</c> is marked by its schema reader
/// </summary>
public static class ConcurrencyColumns
{
    /// <summary>
    /// The types of the columns the crudder can increment
    /// </summary>
    private static readonly Type[] COUNTER_TYPES = [typeof(short), typeof(ushort), typeof(int), typeof(uint), typeof(long), typeof(ulong)];

    /// <summary>
    /// Marks the chosen columns in a schema
    /// </summary>
    /// <param name="schema">The schema</param>
    /// <param name="columns">The columns, as <c>[schema.]table.column</c>, or as the name alone for every table that has it</param>
    /// <returns>The schema with the columns marked</returns>
    /// <exception cref="InvalidOperationException">Thrown when no table has a column, or the column is not a required integer nor one the database changes at every update</exception>
    public static DatabaseSchema Mark(DatabaseSchema schema, IReadOnlyList<string> columns)
    {
        HashSet<string> found = [];
        TableSchema[] tables = [.. schema.Tables.Select(table => table.IsView ? table : table with
        {
            Columns = [.. table.Columns.Select(column =>
            {
                string[] entries = [.. columns.Where(entry => new[] { column.Name, $"{table.Name}.{column.Name}", $"{table.Schema ?? schema.Name}.{table.Name}.{column.Name}" }.Contains(entry, StringComparer.OrdinalIgnoreCase))];
                if (entries.Length == 0 || column.IsConcurrencyToken)
                {
                    found.UnionWith(entries);
                    return column;
                }
                bool isCounter = !column.IsNullable && !column.IsAutoIncrement && !column.IsGenerated && COUNTER_TYPES.Contains(column.ClrType);
                if (table.PrimaryKey.Contains(column.Name) || column.IsGenerated || !(isCounter || column.IsUpdatedOnUpdate))
                {
                    throw new InvalidOperationException($"The column {table.Name}.{column.Name} ({column.DatabaseType}) cannot be a concurrency column: it must be an integer that does not accept NULL, which the crudder increments, or a column the database changes at every update (ON UPDATE CURRENT_TIMESTAMP), outside the primary key");
                }
                found.UnionWith(entries);
                return column with { IsConcurrencyToken = true };
            })]
        })];
        string? unknown = columns.FirstOrDefault(entry => !found.Contains(entry));
        return unknown == null ? schema with { Tables = tables } : throw new InvalidOperationException($"The concurrency column {unknown} does not belong to a generated model");
    }
}
