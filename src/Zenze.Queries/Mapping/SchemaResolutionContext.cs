using Zenze.Queries.Sessions;

namespace Zenze.Queries.Mapping;

/// <summary>
/// Describes one schema reference to resolve and the optional caller using it
/// </summary>
/// <param name="SchemaReference">The generated or explicitly supplied schema reference</param>
public sealed record SchemaResolutionContext(string SchemaReference)
{
    /// <summary>
    /// Gets the calling table map with its already resolved schema, or null for a root map
    /// </summary>
    public TableMapBase? CallerTable { get; init; }

    /// <summary>
    /// Gets the session executing the query, or null when the factory has no session
    /// </summary>
    public QuerySession? Session { get; init; }
}
