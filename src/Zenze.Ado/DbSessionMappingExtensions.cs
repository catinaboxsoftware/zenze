using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Threading;
using System.Threading.Tasks;

namespace Zenze.Ado;

/// <summary>
/// Adds to any session the reading of rows onto objects by the names of the columns, without writing the function that reads each row:
/// the columns are matched with the properties and the constructor parameters of the row type, case and underscores ignored,
/// or by the name given with <see cref="ZenzeColumnNameAttribute"/>
/// </summary>
public static class DbSessionMappingExtensions
{
    /// <summary>
    /// Runs SQL and reads all its rows onto objects of a type, the columns that match no member being ignored
    /// (e.g. <c>GetRowsAsync&lt;User&gt;("SELECT id, user_name FROM users")</c> fills <c>Id</c> and <c>UserName</c>);
    /// a simple type such as <c>int</c> or <c>string</c> reads the first column
    /// </summary>
    /// <typeparam name="TRow">The type of the objects: a class or a record with a public constructor, or a simple type</typeparam>
    /// <param name="session">The session</param>
    /// <param name="sql">The SQL text</param>
    /// <param name="options">The parameters of the command and whether to prepare it, or null for no parameters and the choice of the session</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <returns>The rows read, in order</returns>
    /// <exception cref="InvalidOperationException">Thrown when the type has no public constructor, two members read the same column, or no column matches a member</exception>
    public static Task<List<TRow>> GetRowsAsync<TRow>(this IDbSession session, string sql, CommandOptions? options = null, CancellationToken cancellationToken = default)
    {
        Func<DbDataReader, TRow>? read = null;
        return session.GetRowsAsync(sql, reader => (read ??= RowMapper<TRow>.Get(reader))(reader), options, cancellationToken);
    }

    /// <summary>
    /// Runs SQL and reads its first row onto an object of a type, as <see cref="GetRowsAsync{TRow}(IDbSession, string, CommandOptions, CancellationToken)"/> does,
    /// without reading the others
    /// </summary>
    /// <typeparam name="TRow">The type of the object</typeparam>
    /// <param name="session">The session</param>
    /// <param name="sql">The SQL text</param>
    /// <param name="options">The parameters of the command and whether to prepare it, or null for no parameters and the choice of the session</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <returns>The first row, or the default of the type when there are no rows</returns>
    /// <exception cref="InvalidOperationException">Thrown when the type has no public constructor, two members read the same column, or no column matches a member</exception>
    public static async Task<TRow?> GetRowAsync<TRow>(this IDbSession session, string sql, CommandOptions? options = null, CancellationToken cancellationToken = default)
    {
        await using DbCommandReader result = await session.GetReaderAsync(sql, options, cancellationToken);
        if (!await result.Reader.ReadAsync(cancellationToken))
        {
            return default;
        }
        return RowMapper<TRow>.Get(result.Reader)(result.Reader);
    }
}
