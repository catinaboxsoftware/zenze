using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Threading;
using System.Threading.Tasks;
using Zenze.Queries.Dialects;

namespace Zenze.Queries.Sessions;

/// <summary>
/// Represents the sessions of a scope (e.g. a request), one for each server and dialect, disposed with the scope.
/// The registrations on the same server share the session, so their queries and crudders use one connection and one transaction and can join tables of different schemas.
/// </summary>
/// <param name="dataSources">The data sources of the application</param>
public sealed class ZenzeSessions(ZenzeDataSources dataSources) : IAsyncDisposable, IDisposable
{
    /// <summary>
    /// Holds the sessions of the scope, by dialect and connection string
    /// </summary>
    private readonly Dictionary<(SqlDialectBase Dialect, string ConnectionString), QuerySession> _sessions = [];

    /// <summary>
    /// Serializes the creation of the sessions, for the scopes used by more threads
    /// </summary>
    private readonly Lock _lock = new();

    /// <summary>
    /// Gets the session of the scope on a connection string with a dialect, creating it at the first use
    /// </summary>
    /// <param name="dialect">The dialect of the database</param>
    /// <param name="connectionString">The connection string</param>
    /// <param name="createDataSource">Creates the data source of the driver, when the application has none for the connection string</param>
    /// <returns>The session</returns>
    public QuerySession GetSession(SqlDialectBase dialect, string connectionString, Func<string, DbDataSource> createDataSource)
    {
        lock (_lock)
        {
            //se il server non ha ancora una sessione nello scope la creo, così le registrazioni sullo stesso server condividono connessione e transazione
            if (!_sessions.TryGetValue((dialect, connectionString), out QuerySession? session))
            {
                session = dataSources.GetSessionFactory(dialect, connectionString, createDataSource).Create();
                _sessions[(dialect, connectionString)] = session;
            }
            return session;
        }
    }

    /// <summary>
    /// Disposes the sessions of the scope, rolling back the transactions left open and closing the connections
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        foreach (QuerySession session in _sessions.Values)
        {
            await session.DisposeAsync();
        }
        _sessions.Clear();
    }

    /// <summary>
    /// Disposes the sessions of the scope synchronously
    /// </summary>
    public void Dispose()
    {
        foreach (QuerySession session in _sessions.Values)
        {
            session.Dispose();
        }
        _sessions.Clear();
    }
}
