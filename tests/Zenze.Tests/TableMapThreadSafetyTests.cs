using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Xunit;
using Zenze.Queries.Mapping;
using Zenze.TestFixtures;

namespace Zenze.Tests;

/// <summary>
/// Protects the lists a table map keeps, the columns and the primary key: they are read once, and threads that ask at the same time all get the same list.
/// </summary>
public sealed class TableMapThreadSafetyTests
{
    /// <summary>
    /// Checks that many threads that ask a new table map for its columns and its primary key at the same time get the same list, and the list has the columns in order.
    /// </summary>
    [Fact]
    public void ColumnsAndPrimaryKeyAreTheSameListForEveryThread()
    {
        for (int round = 0; round < 200; round++)
        {
            TableMapBase map = new FixtureTableMap("t");
            IEnumerable<ColumnMapBase>[] columns = new IEnumerable<ColumnMapBase>[16];
            IReadOnlyList<ColumnMapBase>[] keys = new IReadOnlyList<ColumnMapBase>[16];
            Parallel.For(0, 16, new ParallelOptions { MaxDegreeOfParallelism = 16 }, index =>
            {
                columns[index] = map.GetColumns();
                keys[index] = map.GetPrimaryKey();
            });
            Assert.All(columns, list => Assert.Same(columns[0], list));
            Assert.All(keys, list => Assert.Same(keys[0], list));
            Assert.Equal(["id", "name", "notes", "created_at", "status", "updated_at", "name_length"], columns[0].Select(column => column.Name));
            Assert.Equal(["id"], keys[0].Select(column => column.Name));
        }
    }

    /// <summary>
    /// Holds a table map that makes the threads that ask for its columns and its key wait for one another inside the methods that build them,
    /// so that they surely build them at the same time.
    /// </summary>
    private sealed class MeetingTableMap : TableMapBase
    {
        /// <summary>
        /// Holds the barrier where the two threads meet
        /// </summary>
        private readonly Barrier _barrier = new(2);

        /// <summary>
        /// Creates the table map
        /// </summary>
        public MeetingTableMap() : base("t", null)
        {
        }

        /// <inheritdoc />
        protected override IEnumerable<ColumnMapBase> BuildColumns()
        {
            _barrier.SignalAndWait(TimeSpan.FromSeconds(10));
            return [new ColumnMap<int>(this, "id"), new ColumnMap<string>(this, "name")];
        }

        /// <inheritdoc />
        protected override IReadOnlyList<ColumnMapBase> BuildPrimaryKey()
        {
            _barrier.SignalAndWait(TimeSpan.FromSeconds(10));
            return [new ColumnMap<int>(this, "id")];
        }
    }

    /// <summary>
    /// Checks that two threads that are both inside the building of the columns, and then of the key, get the same list: the first one kept wins and the other is dropped.
    /// </summary>
    [Fact]
    public async Task ThreadsThatBuildTheListsTogetherGetTheSameOne()
    {
        TableMapBase map = new MeetingTableMap();
        Task<IReadOnlyList<ColumnMapBase>>[] columns = [Task.Run(() => map.GetColumns()), Task.Run(() => map.GetColumns())];
        IEnumerable<ColumnMapBase>[] columnLists = await Task.WhenAll(columns);
        Assert.Same(columnLists[0], columnLists[1]);
        Task<IReadOnlyList<ColumnMapBase>>[] keys = [Task.Run(() => map.GetPrimaryKey()), Task.Run(() => map.GetPrimaryKey())];
        IReadOnlyList<ColumnMapBase>[] keyLists = await Task.WhenAll(keys);
        Assert.Same(keyLists[0], keyLists[1]);
    }
}
