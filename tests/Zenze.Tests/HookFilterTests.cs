using System.Threading.Tasks;
using Xunit;
using Zenze.Orm;
using Zenze.Providers.MySql;
using Zenze.Queries.Sessions;
using Zenze.TestFixtures;
using Zenze.Tests.Support;

namespace Zenze.Tests;

/// <summary>
/// Protects the choice of the hooks of a crudder: it keeps the ones interested in its entities, and without any it writes as if there were no hooks.
/// </summary>
public sealed class HookFilterTests
{
    /// <summary>
    /// Checks that a crudder given only a hook that is not interested in its entities keeps none and deletes the row without a transaction of its own.
    /// </summary>
    [Fact]
    public async Task HookNotInterestedLeavesTheCrudderWithoutHooks()
    {
        RecordingDbSession recording = new();
        EntityTypeHook other = new(typeof(string));
        FixtureCrudder crudder = new CrudderFactory(new QuerySession(recording, MySqlDialect.Instance), hooks: [other]).Create<FixtureCrudder>();

        Assert.Empty(crudder.Hooks);
        Assert.Equal(typeof(FixtureEntity), Assert.Single(other.Asked));
        Assert.Equal(1, await crudder.DeleteAsync(new FixtureEntity { Id = 1 }));
        Assert.Equal(0, recording.TransactionCount);
        Assert.Equal(0, other.Writes);
    }

    /// <summary>
    /// Checks that a hook interested in the entities of the crudder keeps running, in the transaction of the write, and the crudder keeps only the hooks interested, in the order given.
    /// </summary>
    [Fact]
    public async Task HookInterestedKeepsRunningInTheTransaction()
    {
        RecordingDbSession recording = new();
        EntityTypeHook interested = new(typeof(FixtureEntity));
        EntityTypeHook other = new(typeof(string));
        NoHook everything = new();
        FixtureCrudder crudder = new CrudderFactory(new QuerySession(recording, MySqlDialect.Instance), hooks: [interested, other, everything]).Create<FixtureCrudder>();

        Assert.Equal([interested, everything], crudder.Hooks);
        Assert.Equal(1, await crudder.DeleteAsync(new FixtureEntity { Id = 1 }));
        Assert.Equal(1, recording.TransactionCount);
        Assert.Equal(1, interested.Writes);
        Assert.Equal(0, other.Writes);
    }

    /// <summary>
    /// Checks that a hook that does not say which entities it is interested in runs for all of them, as the hooks written before the choice existed.
    /// </summary>
    [Fact]
    public async Task HookWithoutAChoiceRunsForEveryEntity()
    {
        RecordingDbSession recording = new();
        NoHook everything = new();
        FixtureCrudder crudder = new CrudderFactory(new QuerySession(recording, MySqlDialect.Instance), hooks: [everything]).Create<FixtureCrudder>();

        Assert.Same(everything, Assert.Single(crudder.Hooks));
        Assert.Equal(1, await crudder.DeleteAsync(new FixtureEntity { Id = 1 }));
        Assert.Equal(1, recording.TransactionCount);
    }
}
