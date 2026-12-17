using System;
using System.Collections.Generic;
using System.Linq;
using Zenze.Scaffolding.Generation;

namespace Zenze.Scaffolding.Schema;

/// <summary>
/// The tables and the columns left out of the generated code. Their types are not mapped, so a type without a .NET one in them does not stop the reading of the schema
/// </summary>
/// <param name="Tables">The tables, by name</param>
/// <param name="Columns">The columns, as <c>[schema.]table.column</c></param>
/// <param name="IsExternal">Whether the tables are in a schema other than the one of the connection, read because a relation needs them: their columns are named with the schema, and the tables cannot be left out</param>
public sealed record SchemaExclusions(IReadOnlyList<string> Tables, IReadOnlyList<string> Columns, bool IsExternal = false)
{
    /// <summary>
    /// Gets the .NET type of a column read from the catalog, or <see cref="object"/> for one left out, whose type does not matter
    /// </summary>
    /// <param name="exclusions">What is left out, or null for nothing</param>
    /// <param name="schema">The physical schema being read</param>
    /// <param name="table">The table</param>
    /// <param name="column">The column</param>
    /// <param name="isGuid">Whether the column was asked as GUID: the error is then in the request, and leaving the column out would not solve it</param>
    /// <param name="getType">Maps the type of the column</param>
    /// <returns>The .NET type</returns>
    /// <exception cref="NotSupportedException">Thrown when the type has no .NET mapping, with the options that leave out the column or the table</exception>
    public static Type GetClrType(SchemaExclusions? exclusions, string schema, string table, string column, bool isGuid, Func<Type> getType)
    {
        if (exclusions != null && (exclusions.Tables.Contains(table) || exclusions.FindColumns(schema, table, column).Any()))
        {
            return typeof(object);
        }
        try
        {
            return getType();
        }
        catch (NotSupportedException exception) when (!isGuid)
        {
            string advice = exclusions is { IsExternal: true } ? $"Leave it out with --exclude-column {schema}.{table}.{column}" : $"Leave out the column with --exclude-column {table}.{column}, or the whole table with --exclude-table {table}";
            throw new NotSupportedException($"The column {table}.{column} cannot be generated. {exception.Message}. {advice}", exception);
        }
    }

    /// <summary>
    /// Removes the columns left out from a table, after checking that the code can do without them
    /// </summary>
    /// <param name="schema">The physical schema of the table</param>
    /// <param name="table">The table</param>
    /// <param name="mode">What is generated: the crudders also insert, so a column left out must have a value without them</param>
    /// <param name="removed">Receives the entries of <see cref="Columns"/> found in the table</param>
    /// <returns>The table without the columns</returns>
    /// <exception cref="InvalidOperationException">Thrown when a column left out belongs to the primary key or to a foreign key, or does not accept an insert without it</exception>
    public TableSchema RemoveColumns(string schema, TableSchema table, ScaffoldMode mode, ISet<string> removed)
    {
        List<ColumnSchema> kept = [];
        foreach (ColumnSchema column in table.Columns)
        {
            string[] entries = [.. FindColumns(schema, table.Name, column.Name)];
            if (entries.Length == 0)
            {
                kept.Add(column);
                continue;
            }
            removed.UnionWith(entries);
            string excluded = entries[0];
            if (table.PrimaryKey.Contains(column.Name))
            {
                throw new InvalidOperationException($"The column {excluded} cannot be left out: it belongs to the primary key{(IsExternal ? "" : ". Leave out the table instead")}");
            }
            if (table.ForeignKeys.Any(key => key.Columns.Contains(column.Name)))
            {
                throw new InvalidOperationException($"The column {excluded} cannot be left out: it belongs to a foreign key");
            }
            if (mode == ScaffoldMode.Orm && !column.IsSetOnInsert && !table.IsView)
            {
                throw new InvalidOperationException($"The column {excluded} cannot be left out: it does not accept NULL and has no default, so the generated code could not insert a row. Give it a default,{(IsExternal ? "" : " leave out the table,")} or generate only the maps with --mode query");
            }
        }
        return table with { Columns = kept };
    }

    /// <summary>
    /// Gets the entries of <see cref="Columns"/> that name a column, with or without its schema
    /// </summary>
    /// <param name="schema">The physical schema of the table</param>
    /// <param name="table">The table</param>
    /// <param name="column">The column</param>
    /// <returns>The entries, none when the column is not left out</returns>
    private IEnumerable<string> FindColumns(string schema, string table, string column) => Columns.Where(excluded =>
        string.Equals(excluded, $"{table}.{column}", StringComparison.OrdinalIgnoreCase)
        || (excluded.StartsWith(schema + ".", StringComparison.Ordinal) && string.Equals(excluded[(schema.Length + 1)..], $"{table}.{column}", StringComparison.OrdinalIgnoreCase)));
}
