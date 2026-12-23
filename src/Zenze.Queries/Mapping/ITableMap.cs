using System.Collections.Generic;

namespace Zenze.Queries.Mapping;

/// <summary>
/// Declares the static members of a table map that can be created knowing only its type, implemented by every generated map next to <see cref="TableMapBase"/>.
/// It is an interface because <see cref="TableMapFactory"/> and the crudders create the maps through a static abstract member, without reflection
/// </summary>
/// <typeparam name="TSelf">The map type itself</typeparam>
public interface ITableMap<TSelf> where TSelf : TableMapBase, ITableMap<TSelf>
{
    /// <summary>
    /// Gets the generated default schema reference, or null for the factory default
    /// </summary>
    static virtual string? DefaultSchema => null;

    /// <summary>
    /// Creates a map of the table
    /// </summary>
    /// <param name="alias">The alias, or null for none</param>
    /// <param name="schema">The schema of the table, or null for the default one of the connection</param>
    /// <returns>The map</returns>
    static abstract TSelf Create(string? alias, string? schema);

    /// <summary>
    /// Gets the fixed schema references of column database types, before runtime resolution
    /// </summary>
    static virtual IReadOnlyList<string> TypeSchemaReferences => [];

    /// <summary>
    /// Creates a map using table and type schemas already resolved by the factory
    /// </summary>
    /// <param name="alias">The SQL alias</param>
    /// <param name="schema">The physical table schema</param>
    /// <param name="typeSchemas">The physical type schemas indexed by their generated references</param>
    /// <returns>The map</returns>
    static virtual TSelf Create(string? alias, string? schema, IReadOnlyDictionary<string, string> typeSchemas) => TSelf.Create(alias, schema);
}
