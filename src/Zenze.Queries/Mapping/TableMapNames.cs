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

    /// <summary>
    /// Resolves and validates a schema reference before an immutable map is created
    /// </summary>
    /// <param name="schema">The reference, or null for the connection default</param>
    /// <param name="resolveSchema">The resolver, or null for identity</param>
    /// <returns>The validated physical schema, or null for the connection default</returns>
    /// <exception cref="ArgumentException">Thrown when the resolver returns null or an invalid schema name</exception>
    public static string? ResolveSchema(string? schema, Func<string, string>? resolveSchema) => schema == null ? null : CheckSchema(ResolveTypeSchema(schema, resolveSchema));

    /// <summary>
    /// Resolves the schema of a database type as one identifier, including dots, quotes and backslashes
    /// </summary>
    /// <param name="schema">The schema reference</param>
    /// <param name="resolveSchema">The resolver, or null for identity</param>
    /// <returns>The physical schema, quoted as one identifier by the dialect</returns>
    /// <exception cref="ArgumentException">Thrown when the resolved schema is null, empty or contains control characters</exception>
    public static string ResolveTypeSchema(string schema, Func<string, string>? resolveSchema)
    {
        ArgumentNullException.ThrowIfNull(schema);
        string? resolved = resolveSchema == null ? schema : resolveSchema(schema);
        if (string.IsNullOrWhiteSpace(resolved) || resolved.Any(Char.IsControl))
        {
            throw new ArgumentException("The resolved schema is null, empty or contains a control character", nameof(resolveSchema));
        }
        return resolved;
    }

    extension(TableMapBase table)
    {
        /// <summary>
        /// Gets the table name qualified with its schema, when it has one (e.g. "shop.orders"), otherwise the table name
        /// </summary>
        public string QualifiedName => table.GetSchema() == null ? table.GetName() : $"{table.GetSchema()}.{table.GetName()}";

        /// <summary>
        /// Gets the name that references the table in the rest of the query: its alias, or the qualified name when it has none
        /// </summary>
        public string ReferenceName => table.GetAlias() ?? table.QualifiedName;
    }
}
