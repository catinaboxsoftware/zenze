using System.Collections.Generic;
using Zenze.Queries.Mapping;
using Zenze.Queries.Sessions;

namespace Zenze.Orm;

/// <summary>
/// Creates a crudder through its shared table map factory without reflection
/// </summary>
/// <typeparam name="TSelf">The concrete crudder type</typeparam>
public interface ICrudder<TSelf> where TSelf : ICrudder<TSelf>
{
    /// <summary>
    /// Creates a crudder using the generated or factory default schema
    /// </summary>
    /// <param name="session">The database session</param>
    /// <param name="alias">The SQL alias</param>
    /// <param name="hooks">The write hooks</param>
    /// <param name="tableMapFactory">The shared table map factory</param>
    /// <returns>The crudder</returns>
    static abstract TSelf Create(QuerySession session, string? alias, IReadOnlyList<ICrudderHook> hooks, TableMapFactory tableMapFactory);

    /// <summary>
    /// Creates a crudder using an explicit schema reference, or null for the connection default
    /// </summary>
    /// <param name="session">The database session</param>
    /// <param name="alias">The SQL alias</param>
    /// <param name="schema">The schema reference</param>
    /// <param name="hooks">The write hooks</param>
    /// <param name="tableMapFactory">The shared table map factory</param>
    /// <returns>The crudder</returns>
    static abstract TSelf Create(QuerySession session, string? alias, string? schema, IReadOnlyList<ICrudderHook> hooks, TableMapFactory tableMapFactory);
}

/// <summary>
/// Creates a crudder on an existing typed map while retaining its map factory for related reads
/// </summary>
/// <typeparam name="TSelf">The concrete crudder type</typeparam>
/// <typeparam name="TTableMap">The table map type</typeparam>
public interface ICrudder<TSelf, TTableMap> : ICrudder<TSelf> where TSelf : ICrudder<TSelf, TTableMap> where TTableMap : TableMapBase
{
    /// <summary>
    /// Creates a crudder without modifying the supplied map
    /// </summary>
    /// <param name="session">The database session</param>
    /// <param name="table">The existing map</param>
    /// <param name="hooks">The write hooks</param>
    /// <param name="tableMapFactory">The shared table map factory</param>
    /// <returns>The crudder</returns>
    static abstract TSelf Create(QuerySession session, TTableMap table, IReadOnlyList<ICrudderHook> hooks, TableMapFactory tableMapFactory);
}
