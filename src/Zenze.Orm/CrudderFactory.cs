using System;
using System.Collections.Generic;
using Zenze.Queries;
using Zenze.Queries.Mapping;

namespace Zenze.Orm;

/// <summary>
/// Creates the crudders and the table maps on a database session. A crudder is meant to be created for one use and then dropped, since it keeps the joins
/// added with <c>JoinTableMap</c>: register this factory (e.g. scoped, with its session and the hooks) instead of the crudders.
/// The factory can have a default schema, used by the crudders and maps created without one: e.g. the database of a tenant on a server shared with other tenants.
/// </summary>
/// <param name="session">The database session of the crudders</param>
/// <param name="hooks">The hooks run after every write of the crudders created, in order, or null for none</param>
/// <param name="schema">The default schema of the tables (on MySQL and MariaDB, their database), or null for the default one of the connection</param>
public sealed class CrudderFactory(QuerySession session, IReadOnlyList<ICrudderHook>? hooks = null, string? schema = null)
{
    /// <summary>
    /// Gets the database session of the crudders
    /// </summary>
    public QuerySession Session { get; } = session;

    /// <summary>
    /// Gets the default schema of the tables, or null for the default one of the connection
    /// </summary>
    public string? Schema { get; } = schema;

    /// <summary>
    /// Creates a crudder, with a new map of its table in the default schema of the factory and the hooks of the factory
    /// </summary>
    /// <typeparam name="TCrudder">The crudder type</typeparam>
    /// <param name="alias">The alias of the table, or null for none</param>
    /// <returns>The crudder</returns>
    public TCrudder Create<TCrudder>(string? alias = null) where TCrudder : ICrudder<TCrudder> => Create<TCrudder>(alias, Schema);

    /// <summary>
    /// Creates a crudder, with a new map of its table in the given schema and the hooks of the factory
    /// </summary>
    /// <typeparam name="TCrudder">The crudder type</typeparam>
    /// <param name="alias">The alias of the table, or null for none</param>
    /// <param name="schema">The schema of the table, or null for the default one of the connection (not of the factory)</param>
    /// <returns>The crudder</returns>
    public TCrudder Create<TCrudder>(string? alias, string? schema) where TCrudder : ICrudder<TCrudder>
    {
        return TCrudder.Create(Session, alias, schema, hooks ?? []);
    }

    /// <summary>
    /// Creates a map of a table in the default schema of the factory
    /// </summary>
    /// <typeparam name="TTableMap">The map type</typeparam>
    /// <param name="alias">The alias, or null for none</param>
    /// <returns>The map</returns>
    public TTableMap CreateTableMap<TTableMap>(string? alias = null) where TTableMap : ICreatableTableMap<TTableMap> => TTableMap.Create(alias, Schema);

    /// <summary>
    /// Creates a map of a table in the given schema
    /// </summary>
    /// <typeparam name="TTableMap">The map type</typeparam>
    /// <param name="alias">The alias, or null for none</param>
    /// <param name="schema">The schema of the table, or null for the default one of the connection (not of the factory)</param>
    /// <returns>The map</returns>
    public TTableMap CreateTableMap<TTableMap>(string? alias, string? schema) where TTableMap : ICreatableTableMap<TTableMap> => TTableMap.Create(alias, schema);

    /// <summary>
    /// Creates a crudder on a map created before, e.g. the one used to build the conditions of a complex query, with the hooks of the factory:
    /// <c>crudders.Create&lt;OrderCrudder, OrderTableMap&gt;(o)</c>. Both types are written, since C# cannot infer only one of them
    /// and the crudder must be one of the map type. The map is immutable, so it can be shared by more crudders and queries.
    /// </summary>
    /// <typeparam name="TCrudder">The crudder type, one of the map type</typeparam>
    /// <typeparam name="TTableMap">The map type</typeparam>
    /// <param name="table">The map, with its alias and schema</param>
    /// <returns>The crudder</returns>
    /// <exception cref="ArgumentNullException">Thrown when the map is null</exception>
    public TCrudder Create<TCrudder, TTableMap>(TTableMap table) where TCrudder : ICrudder<TCrudder, TTableMap> where TTableMap : ITableMap
    {
        return TCrudder.Create(Session, table is null ? throw new ArgumentNullException(nameof(table)) : table, hooks ?? []);
    }
}
