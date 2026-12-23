namespace Zenze.Tests.Support;

/// <summary>
/// Represents the tenant chosen in a scope, as a request would choose it from its host, to check the registrations that resolve the database for each scope
/// </summary>
public sealed class TenantChoice
{
    /// <summary>
    /// Gets or sets the server of the tenant
    /// </summary>
    public string Server { get; set; } = "server-a";

    /// <summary>
    /// Gets or sets the schema of the tenant, or null for the default one of the connection
    /// </summary>
    public string? Schema { get; set; }
}
