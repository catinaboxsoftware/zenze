using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Xunit;
using Zenze.Ado;
using Zenze.Orm;
using Zenze.Providers.MySql;
using Zenze.Queries.Sessions;
using Zenze.Queries.Statements;
using Zenze.TestFixtures;
using Zenze.Tests.Support;

namespace Zenze.Tests;

/// <summary>
/// Protects the choice of preparing the commands: the session decides by default, a query, a call with SQL text or a batch can decide for itself, only for its own run.
/// </summary>
public sealed class PreparedQueryTests
{
    /// <summary>
    /// Checks that a query prepares or not as it asks, whatever the session says; a query without a choice and the SQL text follow the session, unless the call chooses.
    /// </summary>
    [Fact]
    public async Task QueriesPrepareAsTheyAskAndTheOthersFollowTheSession()
    {
        RecordingDbSession recording = new();
        await using QuerySession session = new(recording, MySqlDialect.Instance);
        Assert.False(session.PrepareCommands);

        await session.ExecuteAsync(new SelectQuery().Select("a").From("t"));
        await session.ExecuteAsync(new SelectQuery().Select("a").From("t").SetPrepared(true));
        await session.ExecuteAsync("SELECT 1", new CommandOptions { Prepare = true });
        Assert.False(session.PrepareCommands);

        session.PrepareCommands = true;
        Assert.True(recording.PrepareCommands);
        await session.GetScalarAsync<int>(new SelectQuery().Select("a").From("t"));
        await session.GetRowsAsync(new SelectQuery().Select("a").From("t").SetPrepared(false), reader => 1);
        await session.ExecuteAsync("SELECT 2");
        await session.ExecuteAsync("SELECT 3", new CommandOptions { Prepare = false });

        Assert.Equal([false, true, true, true, false, true, false], recording.PreparedSql);
    }

    /// <summary>
    /// Checks that a batch chooses with its own argument, or follows the session, and the choices of its queries do not count.
    /// </summary>
    [Fact]
    public async Task ABatchChoosesForItselfAndIgnoresItsQueries()
    {
        RecordingDbSession recording = new();
        await using QuerySession session = new(recording, MySqlDialect.Instance);
        SelectQuery prepared = new SelectQuery().Select("a").From("t").SetPrepared(true);
        SelectQuery notPrepared = new SelectQuery().Select("b").From("t").SetPrepared(false);

        await Assert.ThrowsAsync<NotSupportedException>(() => session.GetBatchReaderAsync([prepared, prepared]));
        await Assert.ThrowsAsync<NotSupportedException>(() => session.GetBatchReaderAsync([notPrepared], new BatchOptions { Prepare = true }));
        session.PrepareCommands = true;
        await Assert.ThrowsAsync<NotSupportedException>(() => session.GetBatchReaderAsync([notPrepared, notPrepared]));
        await Assert.ThrowsAsync<NotSupportedException>(() => session.GetBatchReaderAsync([prepared], new BatchOptions { Prepare = false }));

        Assert.Equal([false, true, true, false], recording.PreparedBatches);
    }

    /// <summary>
    /// Checks that queries run together keep each its own choice and leave the choice of the session as it was.
    /// </summary>
    [Fact]
    public async Task QueriesRunTogetherKeepTheirOwnChoice()
    {
        RecordingDbSession recording = new();
        await using QuerySession session = new(recording, MySqlDialect.Instance);

        await Task.WhenAll(session.ExecuteAsync(new SelectQuery().Select("a").From("t").SetPrepared(true)), session.ExecuteAsync(new SelectQuery().Select("b").From("t")));

        Assert.False(session.PrepareCommands);
        Assert.Equal([true, false], recording.PreparedSql);
    }

    /// <summary>
    /// Checks that a query has no choice until it is set, and null removes it; its copy and its count query keep the choice, which does not change the SQL text.
    /// </summary>
    [Fact]
    public void CopiesKeepTheChoiceAndTheTextDoesNotChange()
    {
        SelectQuery query = new SelectQuery().Select("a").From("t");
        Assert.Null(query.GetPrepared());
        string text = query.GetQuery(MySqlDialect.Instance).query;

        query.SetPrepared(true);
        Assert.True(query.GetPrepared());
        Assert.Equal(text, query.GetQuery(MySqlDialect.Instance).query);
        Assert.True(query.Clone().GetPrepared());
        Assert.True(query.CreateCountQuery().GetPrepared());
        Assert.False(new DeleteQuery().From("t").SetPrepared(false).GetPrepared());

        //null toglie la scelta della query e torna a quella della sessione
        query.SetPrepared(null);
        Assert.Null(query.GetPrepared());
    }

    /// <summary>
    /// Checks that a dictionary of parameters becomes options with those parameters and the choice of the session, so the text calls take it as before
    /// </summary>
    [Fact]
    public async Task ADictionaryOfParametersBecomesOptions()
    {
        Dictionary<string, object?> parameters = new() { ["@p0"] = 1 };
        CommandOptions options = parameters;
        Assert.Same(parameters, options.Parameters);
        Assert.Null(options.Prepare);

        RecordingDbSession session = new() { PrepareCommands = true };
        await session.ExecuteAsync("SELECT @p0", parameters);
        Assert.Equal([true], session.PreparedSql);
    }

    /// <summary>
    /// Checks that the crudder prepares the queries it builds as it is asked, a query passed by the caller keeps its own choice, and null gives the choice back to the session
    /// </summary>
    [Fact]
    public async Task ACrudderPreparesItsQueriesAndLeavesTheirOwnChoice()
    {
        RecordingDbSession session = new();
        FixtureCrudder crudder = new CrudderFactory(new QuerySession(session, MySqlDialect.Instance)).Create<FixtureCrudder>();
        Assert.Null(crudder.GetPrepared());

        Assert.Same(crudder, crudder.SetPrepared(true));
        Assert.True(crudder.GetPrepared());
        await crudder.SelectAllAsync();
        await crudder.CountAsync();
        await crudder.ExistsAsync();
        await crudder.SelectQueryAsync(crudder.CreateSelectQuery().SetPrepared(false));

        crudder.SetPrepared(null);
        await crudder.CountAsync();

        Assert.Equal([true, true, true, false, false], session.PreparedSql);
    }
}
