using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Data.Common;
using System.Threading.Tasks;
using Zenze.Queries.Dialects;

namespace Zenze.Queries.Sessions;

/// <summary>
/// Represents the data sources of the application, one for each dialect and connection string, created at the first use and disposed with the application (singleton).
/// One data source is one pool of connections: the registrations and the targets on the same server share it, however many schemas they use;
/// the dialect is part of the key, so that two drivers never share a data source, even with the same connection string.
/// </summary>
public sealed class ZenzeDataSources : IAsyncDisposable, IDisposable
{
    /// <summary>
    /// Holds the session factories, with their data source, by dialect and connection string; lazy, so that two threads asking for the same one create a single pool
    /// </summary>
    private readonly ConcurrentDictionary<(SqlDialectBase Dialect, string ConnectionString), Lazy<QuerySessionFactory>> _factories = new();

    /// <summary>
    /// Gets the session factory of a connection string with a dialect, creating its data source at the first use
    /// </summary>
    /// <param name="dialect">The dialect of the database</param>
    /// <param name="connectionString">The connection string</param>
    /// <param name="createDataSource">Creates the data source of the driver, called once for each dialect and connection string</param>
    /// <returns>The session factory</returns>
    public QuerySessionFactory GetSessionFactory(SqlDialectBase dialect, string connectionString, Func<string, DbDataSource> createDataSource)
    {
        Lazy<QuerySessionFactory> factory = _factories.GetOrAdd((dialect, connectionString), key => new Lazy<QuerySessionFactory>(() => new QuerySessionFactory(createDataSource(key.ConnectionString), key.Dialect)));
        try
        {
            return factory.Value;
        }
        catch
        {
            //tolgo la factory fallita, perché Lazy terrebbe l'errore per sempre: la prossima richiesta riprova a creare la data source
            _factories.TryRemove(new KeyValuePair<(SqlDialectBase Dialect, string ConnectionString), Lazy<QuerySessionFactory>>((dialect, connectionString), factory));
            throw;
        }
    }

    /// <summary>
    /// Disposes the data sources created, closing their connections
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        foreach (Lazy<QuerySessionFactory> factory in _factories.Values)
        {
            if (factory.IsValueCreated) await factory.Value.DataSource.DisposeAsync();
        }
        _factories.Clear();
    }

    /// <summary>
    /// Disposes the data sources created synchronously, closing their connections
    /// </summary>
    public void Dispose()
    {
        foreach (Lazy<QuerySessionFactory> factory in _factories.Values)
        {
            if (factory.IsValueCreated) factory.Value.DataSource.Dispose();
        }
        _factories.Clear();
    }
}
