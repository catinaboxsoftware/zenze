using Zenze.Queries.Sessions;

namespace Zenze.Migrations;

/// <summary>
/// Represents a database to migrate: its name, for the reports and the errors, an open session and the schema the scripts run in
/// </summary>
/// <param name="Name">The name of the database, e.g. the key of its registration</param>
/// <param name="Session">The session on the database, which the migrations use alone while they run and do not dispose</param>
public sealed record MigrationTarget(string Name, QuerySession Session)
{
    /// <summary>
    /// Gets the schema the scripts run in (on MySQL and MariaDB the database, on PostgreSQL the search path), or null for the one of the connection
    /// </summary>
    public string? Schema { get; init; }
}
