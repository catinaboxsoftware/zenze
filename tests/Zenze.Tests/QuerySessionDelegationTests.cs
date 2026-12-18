using System;
using System.Collections.Generic;
using System.Data;
using System.Threading;
using System.Threading.Tasks;
using Xunit;
using Zenze.Providers.MySql;
using Zenze.Queries;
using Zenze.Tests.Support;

namespace Zenze.Tests;

/// <summary>
/// Protects the session that runs the queries of the query builder: it passes the transactions and the commands to the session it wraps,
/// and builds the queries with its dialect before running them.
/// </summary>
public sealed class QuerySessionDelegationTests
{
    /// <summary>
    /// The transaction methods and the data readers given as text go to the wrapped session, which has no connection here.
    /// </summary>
    [Fact]
    public async Task TransactionsAndTextCommandsGoToTheWrappedSession()
    {
        RecordingDbSession recording = new();
        await using QuerySession session = new(recording, MySqlDialect.Instance);
        Assert.Null(session.CurrentTransaction);
        Assert.False(session.InTransaction);
        await session.BeginTransactionAsync();
        await session.CommitTransactionAsync();
        await session.RollbackTransactionAsync();
        bool isAfterCommitRun = false;
        await session.AfterCommitAsync(_ =>
        {
            isAfterCommitRun = true;
            return Task.CompletedTask;
        });
        Assert.True(isAfterCommitRun);

        await session.GetDataSetAsync("SELECT 1");
        await session.GetDataTableAsync("SELECT 2");
        await session.GetDataViewAsync("SELECT 3");
        await session.GetDataRowViewAsync("SELECT 4");
        Assert.Equal(["SELECT 1", "SELECT 2", "SELECT 3", "SELECT 4"], recording.Sql);

        await Assert.ThrowsAsync<NotSupportedException>(() => session.GetCommandAsync("SELECT 5"));
        await Assert.ThrowsAsync<NotSupportedException>(() => session.GetReaderAsync("SELECT 6"));
        IReadOnlyList<(string Sql, IReadOnlyDictionary<string, object?>? Parameters)> commands = [("SELECT 7", null)];
        await Assert.ThrowsAsync<NotSupportedException>(() => session.GetBatchReaderAsync(commands));
    }

    /// <summary>
    /// A query given to a reader or a data method is built with the dialect of the session, and its text goes to the wrapped session.
    /// </summary>
    [Fact]
    public async Task QueriesAreBuiltWithTheDialectOfTheSession()
    {
        RecordingDbSession recording = new();
        await using QuerySession session = new(recording, MySqlDialect.Instance);
        SelectQuery query = new SelectQuery().Select("a").From("t");
        await session.GetDataSetAsync(query);
        await session.GetDataViewAsync(query);
        await session.GetDataRowViewAsync(query);
        Assert.Equal(["SELECT `a` FROM `t`", "SELECT `a` FROM `t`", "SELECT `a` FROM `t`"], recording.Sql);
        await Assert.ThrowsAsync<NotSupportedException>(() => session.GetReaderAsync(query));
        session.Dispose();
    }

    /// <summary>
    /// The isolation level goes to the wrapped session; a session written before the level was added keeps working without one, and refuses a level instead of ignoring it.
    /// </summary>
    [Fact]
    public async Task IsolationLevelGoesToTheWrappedSession()
    {
        int runs = 0;
        Task CountAsync(CancellationToken cancellationToken)
        {
            runs++;
            return Task.CompletedTask;
        }
        RecordingDbSession recording = new();
        await using QuerySession session = new(recording, MySqlDialect.Instance);
        await session.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        await session.RunInTransactionAsync(CountAsync, IsolationLevel.Serializable);
        Assert.Equal([IsolationLevel.ReadCommitted, IsolationLevel.Serializable], recording.IsolationLevels);
        Assert.Equal(1, runs);

        await using QuerySession unaware = new(new TableDbSession(new DataTable()), MySqlDialect.Instance);
        await unaware.BeginTransactionAsync(IsolationLevel.Unspecified);
        await unaware.RunInTransactionAsync(CountAsync, IsolationLevel.Unspecified);
        Assert.Equal(2, runs);
        await Assert.ThrowsAsync<NotSupportedException>(() => unaware.BeginTransactionAsync(IsolationLevel.ReadCommitted));
        await Assert.ThrowsAsync<NotSupportedException>(() => unaware.RunInTransactionAsync(CountAsync, IsolationLevel.ReadCommitted));
        Assert.Equal(2, runs);
    }
}
