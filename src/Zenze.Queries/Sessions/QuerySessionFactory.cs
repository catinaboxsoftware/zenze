using System.Data.Common;
using Zenze.Queries.Dialects;

namespace Zenze.Queries.Sessions;

/// <summary>
/// Creates the sessions on a database: its data source (the pool of connections of the driver) and its dialect.
/// Keep one factory for each database for the whole life of the application, and create a session for each unit of work.
/// </summary>
/// <param name="dataSource">The data source of the driver</param>
/// <param name="dialect">The dialect of the database</param>
public sealed class QuerySessionFactory(DbDataSource dataSource, SqlDialectBase dialect)
{
    /// <summary>
    /// Gets the data source of the driver
    /// </summary>
    public DbDataSource DataSource { get; } = dataSource;

    /// <summary>
    /// Gets the dialect of the database
    /// </summary>
    public SqlDialectBase Dialect { get; } = dialect;

    /// <summary>
    /// Creates a session, which opens its connection at the first command
    /// </summary>
    /// <returns>The session, to dispose when the unit of work ends</returns>
    public QuerySession Create() => new(DataSource, Dialect);
}
