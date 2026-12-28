using System;
using Zenze.Queries.Mapping;

namespace Zenze.Queries.Sessions;

/// <summary>
/// Tells where the queries and the crudders of a registration work: the connection string of the server and the default schema of the tables, used by the crudders of Zenze.Orm.
/// Registrations with the same connection string share the data source and, in a scope, the session (one connection and one transaction).
/// </summary>
/// <param name="connectionString">The connection string of the server</param>
/// <param name="schema">The default schema of the tables (on MySQL and MariaDB, their database), or null for the default one of the connection</param>
/// <exception cref="ArgumentException">Thrown when the connection string is empty or the schema is not valid</exception>
public sealed class DatabaseTarget(string connectionString, string? schema = null)
{
    /// <summary>
    /// Gets the connection string of the server
    /// </summary>
    public string ConnectionString { get; } = String.IsNullOrWhiteSpace(connectionString) ? throw new ArgumentException("The connection string is empty", nameof(connectionString)) : connectionString;

    /// <summary>
    /// Gets the default schema of the tables, or null for the default one of the connection
    /// </summary>
    public string? Schema { get; } = TableMapNames.CheckSchema(schema);
}
