using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Zenze.Scaffolding.Schema;

/// <summary>
/// Marks the columns whose JSON text is read and written as an object of a type of the application
/// </summary>
public static class JsonColumns
{
    /// <summary>
    /// Gets whether a text is the name of a type with its namespace, as written in C# (e.g. <c>System.Collections.Generic.List&lt;Shop.Models.Tag&gt;</c>)
    /// </summary>
    /// <param name="type">The text</param>
    /// <returns>True for the name of a type; not for one that ends with a question mark, since the property accepts null anyway</returns>
    public static bool IsTypeName(string type)
    {
        TypeSyntax syntax = SyntaxFactory.ParseTypeName(type);
        return type.Trim().Length > 0 && !syntax.ContainsDiagnostics && syntax.ToFullString() == type && !syntax.DescendantNodesAndSelf().OfType<OmittedTypeArgumentSyntax>().Any() && syntax.DescendantTrivia().All(trivia => trivia.IsKind(SyntaxKind.WhitespaceTrivia)) && syntax is NameSyntax or ArrayTypeSyntax;
    }

    /// <summary>
    /// Marks the chosen columns in a schema
    /// </summary>
    /// <param name="schema">The schema</param>
    /// <param name="types">The type of each column, by <c>[schema.]table.column</c></param>
    /// <returns>The schema with the types of the columns</returns>
    /// <exception cref="InvalidOperationException">Thrown when a column does not exist, does not hold text or belongs to a key</exception>
    public static DatabaseSchema Mark(DatabaseSchema schema, IReadOnlyDictionary<string, string> types)
    {
        HashSet<string> found = [];
        TableSchema[] tables = [.. schema.Tables.Select(table => table with
        {
            Columns = [.. table.Columns.Select(column =>
            {
                string[] entries = [.. types.Keys.Where(entry => new[] { $"{table.Name}.{column.Name}", $"{table.Schema ?? schema.Name}.{table.Name}.{column.Name}" }.Contains(entry, StringComparer.OrdinalIgnoreCase))];
                if (entries.Length == 0)
                {
                    return column;
                }
                found.UnionWith(entries);
                if (column.ClrType != typeof(string) || column.EnumValues.Count > 0 || column.IsTextGuid || table.PrimaryKey.Contains(column.Name) || table.ForeignKeys.Any(key => key.Columns.Contains(column.Name)))
                {
                    throw new InvalidOperationException($"The column {table.Name}.{column.Name} ({column.DatabaseType}) cannot be read as JSON: it must hold text or JSON, outside the keys");
                }
                return column with { JsonType = types[entries[0]] };
            })]
        })];
        string? unknown = types.Keys.FirstOrDefault(entry => !found.Contains(entry));
        return unknown == null ? schema with { Tables = tables } : throw new InvalidOperationException($"The JSON column {unknown} does not belong to a generated model");
    }
}
