namespace Zenze.Queries.Mapping;

/// <summary>
/// Describes one schema reference to resolve and the optional caller using it
/// </summary>
/// <param name="SchemaReference">The generated or explicitly supplied schema reference</param>
/// <param name="CallerTable">The calling table map with its already resolved schema, or null for a root map</param>
/// <param name="Session">The session executing the query, or null when the factory has no session</param>
public sealed record SchemaResolutionContext(string SchemaReference, ITableMap? CallerTable = null, QuerySession? Session = null);
