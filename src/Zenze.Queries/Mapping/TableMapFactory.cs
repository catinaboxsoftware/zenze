using System;
using System.Collections.Generic;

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
    public TTableMap Create<TTableMap>(string? alias = null) where TTableMap : ITableMap<TTableMap> => Create<TTableMap>(alias, TTableMap.DefaultSchema ?? Schema, null, false);

    /// <summary>
    /// Creates a map using an explicit schema reference and optional caller context
    /// </summary>
    /// <typeparam name="TTableMap">The map type</typeparam>
    /// <param name="alias">The SQL alias, or null for none</param>
    /// <param name="schema">The schema reference, or null for the connection default</param>
    /// <param name="callerTable">The calling table, or null for a root map</param>
    /// <returns>A new map with resolved schemas</returns>
    public TTableMap Create<TTableMap>(string? alias, string? schema, ITableMap? callerTable = null) where TTableMap : ITableMap<TTableMap> => Create<TTableMap>(alias, schema, callerTable, false);

    /// <summary>
    /// Creates an internal relation map using the caller's already resolved schema without resolving it again
    /// </summary>
    /// <typeparam name="TTableMap">The map type</typeparam>
    /// <param name="callerTable">The calling table whose physical schema is inherited</param>
    /// <param name="alias">The SQL alias, or null for none</param>
    /// <returns>A new internal relation map</returns>
    public TTableMap CreateRelated<TTableMap>(ITableMap callerTable, string? alias = null) where TTableMap : ITableMap<TTableMap>
    {
        ArgumentNullException.ThrowIfNull(callerTable);
        return Create<TTableMap>(alias, null, callerTable, true);
    }

    /// <summary>
    /// Resolves table and type schema references before invoking a map constructor
    /// </summary>
    /// <typeparam name="TTableMap">The map type</typeparam>
    /// <param name="alias">The SQL alias</param>
    /// <param name="schemaReference">The explicit table schema reference</param>
    /// <param name="callerTable">The optional calling table</param>
    /// <param name="inheritsSchema">Whether to retain the caller's resolved schema</param>
    /// <returns>A new map with resolved schemas</returns>
    private TTableMap Create<TTableMap>(string? alias, string? schemaReference, ITableMap? callerTable, bool inheritsSchema) where TTableMap : ITableMap<TTableMap>
    {
        //risolvo i riferimenti una volta sola e mantengo intatto lo schema già risolto del chiamante
        Func<string, string>? resolve = resolveSchema == null ? null : reference => resolveSchema(new SchemaResolutionContext(reference, callerTable, Session));
        string? physicalSchema = inheritsSchema ? callerTable?.Schema : TableMapNames.ResolveSchema(schemaReference, resolve);
        Dictionary<string, string> typeSchemas = new(StringComparer.Ordinal);
        foreach (string reference in TTableMap.TypeSchemaReferences)
        {
            if (!typeSchemas.ContainsKey(reference))
            {
                typeSchemas.Add(reference, TableMapNames.ResolveTypeSchema(reference, resolve));
            }
        }
        return TTableMap.Create(alias, physicalSchema, typeSchemas);
    }
}
