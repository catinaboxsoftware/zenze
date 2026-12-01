using System;
using System.Collections.Generic;
using System.Linq;

namespace Zenze.Scaffolding.Schema;

/// <summary>
/// Converts schema names exactly once for catalog discovery and generated metadata
/// </summary>
public static class SchemaAliasMapping
{
    /// <summary>
    /// Gets the generated name of a physical schema without recursively replacing aliases
    /// </summary>
    /// <param name="physicalSchema">The schema read from the database</param>
    /// <param name="aliases">The physical-to-generated mappings</param>
    /// <returns>The mapped name, or the original name</returns>
    public static string GetGeneratedName(string physicalSchema, IReadOnlyDictionary<string, string>? aliases) => aliases != null && aliases.TryGetValue(physicalSchema, out string? alias) ? alias : physicalSchema;

    /// <summary>
    /// Gets the physical schema represented by a generated name
    /// </summary>
    /// <param name="generatedSchema">The name used in a custom relation</param>
    /// <param name="aliases">The physical-to-generated mappings</param>
    /// <returns>The unambiguous physical name, or the original name</returns>
    /// <exception cref="InvalidOperationException">Thrown when several physical schemas have the same generated name</exception>
    public static string GetPhysicalName(string generatedSchema, IReadOnlyDictionary<string, string>? aliases)
    {
        string[] matches = aliases?.Where(pair => pair.Value == generatedSchema).Select(pair => pair.Key).ToArray() ?? [];
        if (matches.Length > 1)
        {
            throw new InvalidOperationException($"The generated schema {generatedSchema} refers to multiple physical schemas");
        }
        return matches.Length == 1 ? matches[0] : generatedSchema;
    }

    /// <summary>
    /// Checks a schema name given as an alias: it must not be empty or contain a control character
    /// </summary>
    /// <param name="name">The physical or generated schema name</param>
    /// <returns>The name</returns>
    /// <exception cref="ArgumentException">Thrown when the name is empty or contains a control character</exception>
    public static string Validate(string name) => string.IsNullOrWhiteSpace(name) || name.Any(char.IsControl) ? throw new ArgumentException("A schema alias name is empty or contains a control character", nameof(name)) : name;
}
