using System.Data;
using System.Threading.Tasks;
using Xunit;
using Zenze.Ado;
using Zenze.Providers.MySql;
using Zenze.Queries.Sessions;
using Zenze.Tests.Support;

namespace Zenze.Tests;

/// <summary>
/// Protects the base of the session decorators: a decorator changes only the members it overrides, and every other one reaches the wrapped session.
/// </summary>
public sealed class DbSessionDecoratorBaseTests
{
    /// <summary>
    /// Checks that the overridden member runs the decorator, the others go to the wrapped session, also under a query session, and a transaction without options reaches the overload with options.
    /// </summary>
    [Fact]
    public async Task OnlyTheOverriddenMembersChange()
    {
        RecordingDbSession recording = new();
        CountingSessionDecorator decorator = new(recording);
        await using QuerySession session = new(decorator, MySqlDialect.Instance);
        Assert.Same(decorator, session.Session);
        Assert.Same(recording, decorator.Session);

        await session.ExecuteAsync("DELETE FROM a");
        await session.GetScalarAsync<int>("SELECT 1");
        await session.GetDataTableAsync("SELECT 2");
        await session.BeginTransactionAsync(new TransactionOptions { IsolationLevel = IsolationLevel.Serializable });
        await session.BeforeCommitAsync(_ => Task.CompletedTask);
        await session.AfterRollbackAsync(_ => Task.CompletedTask);
        session.PrepareCommands = true;

        Assert.Equal(1, decorator.Executed);
        Assert.Equal(["DELETE FROM a", "SELECT 1", "SELECT 2"], recording.Sql);
        Assert.Equal([IsolationLevel.Serializable], recording.IsolationLevels);
        Assert.Equal((1, 1, true), (recording.BeforeCommitCount, recording.AfterRollbackCount, recording.PrepareCommands));
        Assert.False(decorator.CanBatch);

        //verifico che la versione senza opzioni passi da quella con le opzioni, l'unica che il decoratore riscrive
        await session.RunInTransactionAsync(_ => Task.CompletedTask);
        await session.RunInTransactionAsync(_ => Task.CompletedTask, new TransactionOptions());
        Assert.Equal(2, decorator.Transactions);
        Assert.Equal([IsolationLevel.Serializable, IsolationLevel.Unspecified, IsolationLevel.Unspecified], recording.IsolationLevels);
    }
}
