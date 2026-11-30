namespace Zenze.Queries.Mapping;

/// <summary>
/// Creates the table maps, e.g. the tables joined to a crudder; each call creates a new map.
/// To take the default schema of a database registered in dependency injection, use <c>CrudderFactory.CreateTableMap</c> of Zenze.Orm instead,
/// or without the ORM pass the schema of the <see cref="DatabaseTarget"/> of the registration (e.g. <c>Create&lt;OrderTableMap&gt;("o", target.Schema)</c>).
/// </summary>
public static class TableMapFactory
{
    /// <summary>
    /// Creates a map of a table
    /// </summary>
    /// <typeparam name="TTableMap">The map type</typeparam>
    /// <param name="alias">The alias, or null for none</param>
    /// <param name="schema">The schema of the table (on MySQL and MariaDB, its database), or null for the default one of the connection</param>
    /// <returns>The map</returns>
    public static TTableMap Create<TTableMap>(string? alias = null, string? schema = null) where TTableMap : ICreatableTableMap<TTableMap> => TTableMap.Create(alias, schema);
}
