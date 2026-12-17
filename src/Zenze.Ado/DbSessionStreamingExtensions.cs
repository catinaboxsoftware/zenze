using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Runtime.CompilerServices;
using System.Threading;

namespace Zenze.Ado;

/// <summary>
/// Adds to any session the reading of rows one at a time, without keeping them all in memory, for exports and reports of many rows.
/// The command runs when the loop starts, and again for every loop on the same result; until the loop ends its connection is busy, so the session runs nothing else
/// </summary>
public static class DbSessionStreamingExtensions
{
    /// <summary>
    /// Reads the rows one at a time, without keeping them all in memory, onto objects of a type by the names of the columns, as <see cref="DbSessionMappingExtensions.GetRowsAsync{TRow}(IDbSession, string, CommandOptions, CancellationToken)"/> does.
    /// The session runs nothing else until the loop ends
    /// </summary>
    /// <typeparam name="TRow">The type of the objects: a class or a record with a public constructor, or a simple type</typeparam>
    /// <param name="session">The session</param>
    /// <param name="sql">The SQL text</param>
    /// <param name="options">The parameters of the command and whether to prepare it, or null for no parameters and the choice of the session</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <returns>The rows, to read with <c>await foreach</c></returns>
    /// <exception cref="InvalidOperationException">Thrown by the loop when the type has no public constructor, two members read the same column, or no column matches a member</exception>
    public static IAsyncEnumerable<TRow> GetRowsStreamingAsync<TRow>(this IDbSession session, string sql, CommandOptions? options = null, CancellationToken cancellationToken = default) => ReadRowsAsync(session, sql, RowMapper<TRow>.Get, options, cancellationToken);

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
    public static IAsyncEnumerable<TRow> GetRowsStreamingAsync<TRow>(this IDbSession session, string sql, Func<DbDataReader, TRow> hydrate, CommandOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(hydrate);
        return ReadRowsAsync(session, sql, _ => hydrate, options, cancellationToken);
    }

    /// <summary>
    /// Runs a command when the loop starts and gives its rows one at a time, closing the reader when the loop ends, also before the last row
    /// </summary>
    /// <typeparam name="TRow">The type of the objects read</typeparam>
    /// <param name="session">The session</param>
    /// <param name="sql">The SQL text</param>
    /// <param name="createHydrate">Creates the function that reads a row, called on the first one</param>
    /// <param name="options">The parameters of the command and whether to prepare it</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <returns>The rows</returns>
    private static async IAsyncEnumerable<TRow> ReadRowsAsync<TRow>(IDbSession session, string sql, Func<DbDataReader, Func<DbDataReader, TRow>> createHydrate, CommandOptions? options, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        DbCommandReader result = await session.GetReaderAsync(sql, options, cancellationToken);
        DbSession? owner = session as DbSession;
        owner?.IsStreaming = true;
        bool isRowHeld = false;
        try
        {
            Func<DbDataReader, TRow>? hydrate = null;
            while (await result.Reader.ReadAsync(cancellationToken))
            {
                //se la lettura della riga fallisce o il ciclo del chiamante si ferma, l'esecuzione passa al finally con le altre righe ancora da leggere
                isRowHeld = true;
                hydrate ??= createHydrate(result.Reader);
                yield return hydrate(result.Reader);
                isRowHeld = false;
            }
        }
        finally
        {
            owner?.IsStreaming = false;

            //annullo il comando lasciato a metà, perché chiudendolo il driver leggerebbe tutte le righe rimaste; non in una transazione, che PostgreSQL renderebbe inutilizzabile
            bool isCanceled = isRowHeld && !session.InTransaction;
            if (isCanceled)
            {
                result.Command.Cancel();
            }
            try
            {
                await result.DisposeAsync();
            }
            catch (DbException) when (isCanceled)
            {
                //ignoro: è l'annullamento che ho chiesto
            }
        }
    }
}
