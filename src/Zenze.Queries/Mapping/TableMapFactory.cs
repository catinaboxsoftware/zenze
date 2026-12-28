using System;
using System.Collections.Generic;
using Zenze.Queries.Sessions;

namespace Zenze.Queries.Mapping;

/// <summary>
/// Creates immutable table maps and resolves their table and type schema references in the current scope
/// </summary>
/// <param name="session">The calling session, or null when maps are created independently of a session</param>
/// <param name="schema">The default schema reference, or null for the connection default</param>
/// <param name="resolveSchema">Resolves a schema request, or null to use references literally</param>
public sealed class TableMapFactory(QuerySession? session = null, string? schema = null, Func<SchemaResolutionContext, string>? resolveSchema = null)
{
    /// <summary>
    /// Holds the function that resolves the logical schemas, or null to keep them as they are
    /// </summary>
    private readonly Func<SchemaResolutionContext, string>? _resolver = resolveSchema;

    /// <summary>
    /// Gets the session supplied as resolution context
    /// </summary>
    public QuerySession? Session { get; } = session;

    /// <summary>
    /// Gets the default schema reference
    /// </summary>
    public string? Schema { get; } = schema;

    /// <summary>
    /// Creates a map using its generated schema reference before the factory default
    /// </summary>
    /// <typeparam name="TTableMap">The map type</typeparam>
    /// <param name="alias">The SQL alias, or null for none</param>
    /// <returns>A new map with resolved schemas</returns>
    public TTableMap Create<TTableMap>(string? alias = null) where TTableMap : TableMapBase, ITableMap<TTableMap> => Create<TTableMap>(alias, TTableMap.DefaultSchema ?? Schema, null, false);

    /// <summary>
    /// Creates a map using an explicit schema reference, where null means the connection default
    /// </summary>
    /// <typeparam name="TTableMap">The map type</typeparam>
    /// <param name="alias">The SQL alias, or null for none</param>
    /// <param name="schema">The schema reference, or null for the connection default</param>
    /// <returns>A new map with resolved schemas</returns>
    public TTableMap Create<TTableMap>(string? alias, string? schema) where TTableMap : TableMapBase, ITableMap<TTableMap> => Create<TTableMap>(alias, schema, null, false);

    /// <summary>
    /// Creates a map using an explicit schema reference and the calling table as context of the resolver
    /// </summary>
    /// <typeparam name="TTableMap">The map type</typeparam>
    /// <param name="alias">The SQL alias, or null for none</param>
    /// <param name="schema">The schema reference, or null for the connection default</param>
    /// <param name="callerTable">The calling table given to the resolver</param>
    /// <returns>A new map with resolved schemas</returns>
    public TTableMap Create<TTableMap>(string? alias, string? schema, TableMapBase callerTable) where TTableMap : TableMapBase, ITableMap<TTableMap>
    {
        ArgumentNullException.ThrowIfNull(callerTable);
        return Create<TTableMap>(alias, schema, callerTable, false);
    }

    /// <summary>
    /// Creates a map in the same schema as another map, keeping its already resolved physical schema without resolving it again
    /// </summary>
    /// <typeparam name="TTableMap">The map type</typeparam>
    /// <param name="alias">The SQL alias, or null for none</param>
    /// <param name="relatedTable">The map whose physical schema is inherited</param>
    /// <returns>A new map in the schema of <paramref name="relatedTable"/></returns>
    public TTableMap Create<TTableMap>(string? alias, TableMapBase relatedTable) where TTableMap : TableMapBase, ITableMap<TTableMap>
    {
        ArgumentNullException.ThrowIfNull(relatedTable);
        return Create<TTableMap>(alias, null, relatedTable, true);
    }

    /// <summary>
    /// Resolves table and type schema references before invoking a map constructor
    /// </summary>
    /// <typeparam name="TTableMap">The map type</typeparam>
    /// <param name="alias">The SQL alias</param>
    /// <param name="schemaReference">The explicit table schema reference</param>
    /// <param name="callerTable">The optional calling table</param>
    /// <param name="inheritsSchema">Whether to keep the caller's resolved schema</param>
    /// <returns>A new map with resolved schemas</returns>
    private TTableMap Create<TTableMap>(string? alias, string? schemaReference, TableMapBase? callerTable, bool inheritsSchema) where TTableMap : TableMapBase, ITableMap<TTableMap>
    {
        //risolvo i riferimenti una volta sola e mantengo intatto lo schema già risolto del chiamante
        Func<string, string>? resolve = _resolver == null ? null : reference => _resolver(new SchemaResolutionContext(reference) { CallerTable = callerTable, Session = Session });
        string? physicalSchema = inheritsSchema ? callerTable?.GetSchema() : TableMapNames.ResolveSchema(schemaReference, resolve);
        Dictionary<string, string> typeSchemas = new(StringComparer.Ordinal);
        foreach (string reference in TTableMap.TypeSchemaReferences)
        {
            if (!typeSchemas.ContainsKey(reference)) typeSchemas.Add(reference, TableMapNames.ResolveTypeSchema(reference, resolve));
        }
        return TTableMap.Create(alias, physicalSchema, typeSchemas);
    }
}
