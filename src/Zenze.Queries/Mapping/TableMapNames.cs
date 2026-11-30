using System;
using System.Linq;

namespace Zenze.Queries.Mapping;

/// <summary>
/// The names a mapped table takes in a query, derived from its schema, name and alias, and the check of the schema names
/// </summary>
public static class TableMapNames
{
    /// <summary>
    /// Checks a schema name before it is used to qualify tables: it must not be empty, contain a dot (it would be split into two names),
    /// a backslash or a control character (refused in the type names of the casts)
    /// </summary>
    /// <param name="schema">The schema name, or null for none</param>
    /// <returns>The schema name</returns>
    /// <exception cref="ArgumentException">Thrown when the schema name is not valid</exception>
    public static string? CheckSchema(string? schema) => schema == null || (!String.IsNullOrWhiteSpace(schema) && !schema.Any(character => character == '.' || character == '\\' || Char.IsControl(character))) ? schema : throw new ArgumentException($"The schema \"{schema}\" is empty or contains a dot, a backslash or a control character", nameof(schema));

    extension(ITableMap table)
    {
        /// <summary>
        /// Gets the table name qualified with its schema, when it has one (e.g. "shop.orders"), otherwise the table name
        /// </summary>
        public string QualifiedName => table.Schema == null ? table.Name : $"{table.Schema}.{table.Name}";

        /// <summary>
        /// Gets the name that references the table in the rest of the query: its alias, or the qualified name when it has none
        /// </summary>
        public string ReferenceName => table.Alias ?? table.QualifiedName;
    }
}
