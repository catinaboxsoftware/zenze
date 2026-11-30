using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Zenze.Ado;

namespace Zenze.Queries;

/// <summary>
/// Adds to a query session the reading of rows onto objects by the names of the columns, for SQL text and for the queries of the query builder:
/// the columns are matched with the properties and the constructor parameters of the row type, case and underscores ignored,
/// or by the name given with <see cref="ZenzeColumnNameAttribute"/>
/// </summary>
public static class QuerySessionMappingExtensions
{
    /// <summary>
    /// Runs SQL and reads all its rows onto objects of a type, as <see cref="DbSessionMappingExtensions.GetRowsAsync{TRow}(IDbSession, string, IReadOnlyDictionary{string, object}, CancellationToken)"/> does
    /// </summary>
    /// <typeparam name="TRow">The type of the objects: a class or a record with a public constructor, or a simple type</typeparam>
    /// <param name="session">The session</param>
    /// <param name="sql">The SQL text</param>
    /// <param name="parameters">The parameters referenced by the text, or null for none</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <returns>The rows read, in order</returns>
    /// <exception cref="InvalidOperationException">Thrown when the type has no public constructor, two members read the same column, or no column matches a member</exception>
    public static Task<List<TRow>> GetRowsAsync<TRow>(this QuerySession session, string sql, IReadOnlyDictionary<string, object?>? parameters = null, CancellationToken cancellationToken = default) => DbSessionMappingExtensions.GetRowsAsync<TRow>(session, sql, parameters, cancellationToken);

    /// <summary>
    /// Builds a query with the dialect of the session, runs it and reads all its rows onto objects of a type
    /// </summary>
    /// <typeparam name="TRow">The type of the objects: a class or a record with a public constructor, or a simple type</typeparam>
    /// <param name="session">The session</param>
    /// <param name="query">The query</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <returns>The rows read, in order</returns>
    /// <exception cref="InvalidOperationException">Thrown when the type has no public constructor, two members read the same column, or no column matches a member</exception>
    public static Task<List<TRow>> GetRowsAsync<TRow>(this QuerySession session, IQuery query, CancellationToken cancellationToken = default)
    {
        (string sql, Dictionary<string, object?> parameters) = query.GetQuery(session.Dialect);
        return DbSessionMappingExtensions.GetRowsAsync<TRow>(session, sql, parameters, cancellationToken);
    }

    /// <summary>
    /// Runs SQL and reads its first row onto an object of a type, without reading the others
    /// </summary>
    /// <typeparam name="TRow">The type of the object</typeparam>
    /// <param name="session">The session</param>
    /// <param name="sql">The SQL text</param>
    /// <param name="parameters">The parameters referenced by the text, or null for none</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <returns>The first row, or the default of the type when there are no rows</returns>
    /// <exception cref="InvalidOperationException">Thrown when the type has no public constructor, two members read the same column, or no column matches a member</exception>
    public static Task<TRow?> GetRowAsync<TRow>(this QuerySession session, string sql, IReadOnlyDictionary<string, object?>? parameters = null, CancellationToken cancellationToken = default) => DbSessionMappingExtensions.GetRowAsync<TRow>(session, sql, parameters, cancellationToken);

    /// <summary>
    /// Builds a query with the dialect of the session, runs it and reads its first row onto an object of a type, without reading the others
    /// </summary>
    /// <typeparam name="TRow">The type of the object</typeparam>
    /// <param name="session">The session</param>
    /// <param name="query">The query</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <returns>The first row, or the default of the type when there are no rows</returns>
    /// <exception cref="InvalidOperationException">Thrown when the type has no public constructor, two members read the same column, or no column matches a member</exception>
    public static Task<TRow?> GetRowAsync<TRow>(this QuerySession session, IQuery query, CancellationToken cancellationToken = default)
    {
        (string sql, Dictionary<string, object?> parameters) = query.GetQuery(session.Dialect);
        return DbSessionMappingExtensions.GetRowAsync<TRow>(session, sql, parameters, cancellationToken);
    }
}
