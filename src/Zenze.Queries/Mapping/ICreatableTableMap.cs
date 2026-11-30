namespace Zenze.Queries.Mapping;

/// <summary>
/// A table map that can be created knowing only its type, implemented by every generated map.
/// It is an interface because <see cref="TableMapFactory"/> and the crudders create the maps through a static abstract member, without reflection.
/// </summary>
/// <typeparam name="TSelf">The map type</typeparam>
public interface ICreatableTableMap<TSelf> : ITableMap where TSelf : ICreatableTableMap<TSelf>
{
    /// <summary>
    /// Creates a map of the table
    /// </summary>
    /// <param name="alias">The alias, or null for none</param>
    /// <param name="schema">The schema of the table, or null for the default one of the connection</param>
    /// <returns>The map</returns>
    static abstract TSelf Create(string? alias, string? schema);
}
