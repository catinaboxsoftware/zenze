using System;
using System.Collections.Generic;
using Zenze.Queries;
using Zenze.Queries.Mapping;

namespace Zenze.Orm;

/// <summary>
/// Creates crudders on one session using a shared table map factory and its scoped schema resolver
/// </summary>
public sealed class CrudderFactory
{
    /// <summary>
    /// Holds the write hooks used by the created crudders
    /// </summary>
    private readonly IReadOnlyList<ICrudderHook> _hooks;

    /// <summary>
    /// Creates a standalone factory and its table map factory
    /// </summary>
    /// <param name="session">The database session</param>
    /// <param name="hooks">The write hooks, or null for none</param>
    /// <param name="schema">The default schema reference, or null for the connection default</param>
    /// <param name="resolveSchema">Resolves schema requests, or null for identity</param>
    public CrudderFactory(QuerySession session, IReadOnlyList<ICrudderHook>? hooks = null, string? schema = null, Func<SchemaResolutionContext, string>? resolveSchema = null) : this(session, new TableMapFactory(session, schema, resolveSchema), hooks)
    {
    }

    /// <summary>
    /// Creates a factory using the supplied table map factory
    /// </summary>
    /// <param name="session">The database session</param>
    /// <param name="tableMapFactory">The shared table map factory</param>
    /// <param name="hooks">The write hooks, or null for none</param>
    /// <exception cref="ArgumentException">Thrown when the map factory belongs to a different session</exception>
    public CrudderFactory(QuerySession session, TableMapFactory tableMapFactory, IReadOnlyList<ICrudderHook>? hooks)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(tableMapFactory);
        if (tableMapFactory.Session != null && !ReferenceEquals(tableMapFactory.Session, session))
        {
            throw new ArgumentException("The table map factory belongs to a different query session", nameof(tableMapFactory));
        }
        Session = session;
        TableMapFactory = tableMapFactory;
        _hooks = hooks ?? [];
    }

    /// <summary>
    /// Gets the session used to execute queries
    /// </summary>
    public QuerySession Session { get; }

    /// <summary>
    /// Gets the shared factory that creates table maps and resolves their schema references
    /// </summary>
    public TableMapFactory TableMapFactory { get; }

    /// <summary>
    /// Gets the default schema reference of the table map factory
    /// </summary>
    public string? Schema => TableMapFactory.Schema;

    /// <summary>
    /// Creates a crudder using its generated or factory default schema
    /// </summary>
    /// <typeparam name="TCrudder">The crudder type</typeparam>
    /// <param name="alias">The SQL alias, or null for none</param>
    /// <returns>The crudder</returns>
    public TCrudder Create<TCrudder>(string? alias = null) where TCrudder : ICrudder<TCrudder> => TCrudder.Create(Session, alias, _hooks, TableMapFactory);

    /// <summary>
    /// Creates a crudder using an explicit schema reference
    /// </summary>
    /// <typeparam name="TCrudder">The crudder type</typeparam>
    /// <param name="alias">The SQL alias, or null for none</param>
    /// <param name="schema">The schema reference, or null for the connection default</param>
    /// <returns>The crudder</returns>
    public TCrudder Create<TCrudder>(string? alias, string? schema) where TCrudder : ICrudder<TCrudder> => TCrudder.Create(Session, alias, schema, _hooks, TableMapFactory);

    /// <summary>
    /// Creates a table map through the shared factory
    /// </summary>
    /// <typeparam name="TTableMap">The map type</typeparam>
    /// <param name="alias">The SQL alias, or null for none</param>
    /// <returns>The map</returns>
    public TTableMap CreateTableMap<TTableMap>(string? alias = null) where TTableMap : ITableMap<TTableMap> => TableMapFactory.Create<TTableMap>(alias);

    /// <summary>
    /// Creates a table map through the shared factory using an explicit schema reference
    /// </summary>
    /// <typeparam name="TTableMap">The map type</typeparam>
    /// <param name="alias">The SQL alias</param>
    /// <param name="schema">The schema reference, or null for the connection default</param>
    /// <returns>The map</returns>
    public TTableMap CreateTableMap<TTableMap>(string? alias, string? schema) where TTableMap : ITableMap<TTableMap> => TableMapFactory.Create<TTableMap>(alias, schema);

    /// <summary>
    /// Creates a crudder on an existing map without resolving it again
    /// </summary>
    /// <typeparam name="TCrudder">The crudder type</typeparam>
    /// <typeparam name="TTableMap">The map type</typeparam>
    /// <param name="table">The existing map</param>
    /// <returns>The crudder</returns>
    public TCrudder Create<TCrudder, TTableMap>(TTableMap table) where TCrudder : ICrudder<TCrudder, TTableMap> where TTableMap : ITableMap
    {
        ArgumentNullException.ThrowIfNull(table);
        return TCrudder.Create(Session, table, _hooks, TableMapFactory);
    }

    /// <summary>
    /// Creates a batch on the session of the factory, to read the rows of more crudders in one round trip
    /// </summary>
    /// <returns>The empty batch</returns>
    public CrudderBatch CreateBatch() => new(Session);
}
