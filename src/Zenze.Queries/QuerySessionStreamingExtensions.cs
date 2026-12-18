using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Threading;
using Zenze.Ado;

namespace Zenze.Queries;

/// <summary>
/// Adds to a query session the reading of rows one at a time, without keeping them all in memory, for SQL text and for the queries of the query builder.
/// The command runs when the loop starts, and again for every loop on the same result; until the loop ends its connection is busy, so the session runs nothing else
/// </summary>
public static class QuerySessionStreamingExtensions
{
    /// <summary>
    /// Reads the rows one at a time, without keeping them all in memory, onto objects of a type by the names of the columns. The session runs nothing else until the loop ends
    /// </summary>
    /// <typeparam name="TRow">The type of the objects: a class or a record with a public constructor, or a simple type</typeparam>
    /// <param name="session">The session</param>
    /// <param name="sql">The SQL text</param>
    /// <param name="options">The parameters of the command and whether to prepare it, or null for no parameters and the choice of the session</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <returns>The rows, to read with <c>await foreach</c></returns>
    /// <exception cref="InvalidOperationException">Thrown by the loop when the type has no public constructor, two members read the same column, or no column matches a member</exception>
    public static IAsyncEnumerable<TRow> GetRowsStreamingAsync<TRow>(this QuerySession session, string sql, CommandOptions? options = null, CancellationToken cancellationToken = default) => DbSessionStreamingExtensions.GetRowsStreamingAsync<TRow>(session.Session, sql, options, cancellationToken);

    /// <summary>
    /// Reads the rows one at a time, without keeping them all in memory, with a function written by the caller. The session runs nothing else until the loop ends
    /// </summary>
    /// <typeparam name="TRow">The type of the objects read</typeparam>
    /// <param name="session">The session</param>
    /// <param name="sql">The SQL text</param>
    /// <param name="hydrate">Creates an object from the current row of the reader</param>
    /// <param name="options">The parameters of the command and whether to prepare it, or null for no parameters and the choice of the session</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <returns>The rows, to read with <c>await foreach</c></returns>
    public static IAsyncEnumerable<TRow> GetRowsStreamingAsync<TRow>(this QuerySession session, string sql, Func<DbDataReader, TRow> hydrate, CommandOptions? options = null, CancellationToken cancellationToken = default) => DbSessionStreamingExtensions.GetRowsStreamingAsync(session.Session, sql, hydrate, options, cancellationToken);

    /// <summary>
    /// Builds a query with the dialect of the session and reads its rows one at a time, without keeping them all in memory, onto objects of a type by the names of the columns. The session runs nothing else until the loop ends
    /// </summary>
    /// <typeparam name="TRow">The type of the objects: a class or a record with a public constructor, or a simple type</typeparam>
    /// <param name="session">The session</param>
    /// <param name="query">The query, built now: later changes to it do not count</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <returns>The rows, to read with <c>await foreach</c></returns>
    /// <exception cref="InvalidOperationException">Thrown by the loop when the type has no public constructor, two members read the same column, or no column matches a member</exception>
    public static IAsyncEnumerable<TRow> GetRowsStreamingAsync<TRow>(this QuerySession session, IQuery query, CancellationToken cancellationToken = default)
    {
        (string sql, Dictionary<string, object?> parameters) = query.GetQuery(session.Dialect);
        return DbSessionStreamingExtensions.GetRowsStreamingAsync<TRow>(session.Session, sql, new CommandOptions { Parameters = parameters, Prepare = query.GetPrepared() }, cancellationToken);
    }

    /// <summary>
    /// Builds a query with the dialect of the session and reads its rows one at a time, without keeping them all in memory, with a function written by the caller. The session runs nothing else until the loop ends
    /// </summary>
    /// <typeparam name="TRow">The type of the objects read</typeparam>
    /// <param name="session">The session</param>
    /// <param name="query">The query, built now: later changes to it do not count</param>
    /// <param name="hydrate">Creates an object from the current row of the reader</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <returns>The rows, to read with <c>await foreach</c></returns>
    public static IAsyncEnumerable<TRow> GetRowsStreamingAsync<TRow>(this QuerySession session, IQuery query, Func<DbDataReader, TRow> hydrate, CancellationToken cancellationToken = default)
    {
        (string sql, Dictionary<string, object?> parameters) = query.GetQuery(session.Dialect);
        return DbSessionStreamingExtensions.GetRowsStreamingAsync(session.Session, sql, hydrate, new CommandOptions { Parameters = parameters, Prepare = query.GetPrepared() }, cancellationToken);
    }
}
