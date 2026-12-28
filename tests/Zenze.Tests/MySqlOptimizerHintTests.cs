using System;
using Xunit;
using Zenze.Providers.MySql;
using Zenze.Queries.Mapping;
using Zenze.Queries.Modifiers;
using Zenze.Queries.Statements;
using Zenze.Tests.Support;
using static Zenze.Tests.Support.Sql;

namespace Zenze.Tests;

/// <summary>
/// Protects the optimizer hints of MySQL: each hint is written with the name of MySQL, with the table names or the aliases of the mapped tables, and the invalid arguments are refused.
/// </summary>
public sealed class MySqlOptimizerHintTests
{
    /// <summary>
    /// Gets the text of the comment of a hint, written in a query on a table
    /// </summary>
    private static string GetHint(OptimizerHint hint)
    {
        string sql = GetMySql(new SelectQuery().Select("a").From("t").AddHint(hint));
        return sql["SELECT ".Length..sql.IndexOf(" `a`", StringComparison.Ordinal)];
    }

    /// <summary>
    /// Checks that the hints on the order of the joins and on the join algorithms are written with the tables given as names or as mapped tables, which use their alias.
    /// </summary>
    [Fact]
    public void JoinHintsAcceptNamesAndMappedTables()
    {
        TestTableMap users = new("users", "u");
        TestTableMap orders = new("orders", null);
        Assert.Equal("/*+ RESOURCE_GROUP(`batch`) */", GetHint(OptimizerHint.ResourceGroup("batch")));
        Assert.Equal("/*+ JOIN_FIXED_ORDER() */", GetHint(OptimizerHint.JoinFixedOrder()));
        Assert.Equal("/*+ JOIN_ORDER(`u`, `orders`) */", GetHint(OptimizerHint.JoinOrder(users, orders)));
        Assert.Equal("/*+ JOIN_PREFIX(`a`, `b`) */", GetHint(OptimizerHint.JoinPrefix("a", "b")));
        Assert.Equal("/*+ JOIN_PREFIX(`u`, `orders`) */", GetHint(OptimizerHint.JoinPrefix(users, orders)));
        Assert.Equal("/*+ JOIN_SUFFIX(`a`, `b`) */", GetHint(OptimizerHint.JoinSuffix("a", "b")));
        Assert.Equal("/*+ JOIN_SUFFIX(`u`, `orders`) */", GetHint(OptimizerHint.JoinSuffix(users, orders)));
        Assert.Equal("/*+ BNL() */", GetHint(OptimizerHint.Bnl()));
        Assert.Equal("/*+ BNL(`a`) */", GetHint(OptimizerHint.Bnl("a")));
        Assert.Equal("/*+ BNL(`u`) */", GetHint(OptimizerHint.Bnl(users)));
        Assert.Equal("/*+ NO_BNL() */", GetHint(OptimizerHint.NoBnl()));
        Assert.Equal("/*+ NO_BNL(`a`) */", GetHint(OptimizerHint.NoBnl("a")));
        Assert.Equal("/*+ NO_BNL(`u`) */", GetHint(OptimizerHint.NoBnl(users)));
        Assert.Equal("/*+ BKA() */", GetHint(OptimizerHint.Bka()));
        Assert.Equal("/*+ BKA(`a`) */", GetHint(OptimizerHint.Bka("a")));
        Assert.Equal("/*+ BKA(`u`) */", GetHint(OptimizerHint.Bka(users)));
        Assert.Equal("/*+ NO_BKA() */", GetHint(OptimizerHint.NoBka()));
        Assert.Equal("/*+ NO_BKA(`a`) */", GetHint(OptimizerHint.NoBka("a")));
        Assert.Equal("/*+ NO_BKA(`u`) */", GetHint(OptimizerHint.NoBka(users)));
        Assert.Equal("/*+ MERGE() */", GetHint(OptimizerHint.Merge()));
        Assert.Equal("/*+ MERGE(`a`) */", GetHint(OptimizerHint.Merge("a")));
        Assert.Equal("/*+ MERGE(`u`) */", GetHint(OptimizerHint.Merge(users)));
        Assert.Equal("/*+ NO_MERGE(`a`) */", GetHint(OptimizerHint.NoMerge("a")));
        Assert.Equal("/*+ NO_MERGE(`u`) */", GetHint(OptimizerHint.NoMerge(users)));
        Assert.Throws<ArgumentException>(() => OptimizerHint.JoinOrder(Array.Empty<TableMapBase>()));
    }

    /// <summary>
    /// Checks that the hints on the indexes are written with the table given as a name or as a mapped table, and an empty index name is refused.
    /// </summary>
    [Fact]
    public void IndexHintsAcceptNamesAndMappedTables()
    {
        TestTableMap users = new("users", "u");
        Assert.Equal("/*+ INDEX(`u` `i1`, `i2`) */", GetHint(OptimizerHint.Index(users, "i1", "i2")));
        Assert.Equal("/*+ NO_INDEX(`u` `i1`) */", GetHint(OptimizerHint.NoIndex(users, "i1")));
        Assert.Equal("/*+ JOIN_INDEX(`t` `i1`) */", GetHint(OptimizerHint.JoinIndex("t", "i1")));
        Assert.Equal("/*+ JOIN_INDEX(`u` `i1`) */", GetHint(OptimizerHint.JoinIndex(users, "i1")));
        Assert.Equal("/*+ NO_JOIN_INDEX(`t` `i1`) */", GetHint(OptimizerHint.NoJoinIndex("t", "i1")));
        Assert.Equal("/*+ NO_JOIN_INDEX(`u` `i1`) */", GetHint(OptimizerHint.NoJoinIndex(users, "i1")));
        Assert.Equal("/*+ GROUP_INDEX(`t` `i1`) */", GetHint(OptimizerHint.GroupIndex("t", "i1")));
        Assert.Equal("/*+ GROUP_INDEX(`u` `i1`) */", GetHint(OptimizerHint.GroupIndex(users, "i1")));
        Assert.Equal("/*+ NO_GROUP_INDEX(`t` `i1`) */", GetHint(OptimizerHint.NoGroupIndex("t", "i1")));
        Assert.Equal("/*+ NO_GROUP_INDEX(`u` `i1`) */", GetHint(OptimizerHint.NoGroupIndex(users, "i1")));
        Assert.Equal("/*+ ORDER_INDEX(`t` `i1`) */", GetHint(OptimizerHint.OrderIndex("t", "i1")));
        Assert.Equal("/*+ ORDER_INDEX(`u` `i1`) */", GetHint(OptimizerHint.OrderIndex(users, "i1")));
        Assert.Equal("/*+ NO_ORDER_INDEX(`t` `i1`) */", GetHint(OptimizerHint.NoOrderIndex("t", "i1")));
        Assert.Equal("/*+ NO_ORDER_INDEX(`u` `i1`) */", GetHint(OptimizerHint.NoOrderIndex(users, "i1")));
        Assert.Equal("/*+ SKIP_SCAN(`t` `i1`) */", GetHint(OptimizerHint.SkipScan("t", "i1")));
        Assert.Equal("/*+ SKIP_SCAN(`u` `i1`) */", GetHint(OptimizerHint.SkipScan(users, "i1")));
        Assert.Equal("/*+ NO_SKIP_SCAN(`t` `i1`) */", GetHint(OptimizerHint.NoSkipScan("t", "i1")));
        Assert.Equal("/*+ NO_SKIP_SCAN(`u` `i1`) */", GetHint(OptimizerHint.NoSkipScan(users, "i1")));
        Assert.Equal("/*+ MRR(`t` `i1`) */", GetHint(OptimizerHint.Mrr("t", "i1")));
        Assert.Equal("/*+ MRR(`u` `i1`) */", GetHint(OptimizerHint.Mrr(users, "i1")));
        Assert.Equal("/*+ NO_MRR(`t` `i1`) */", GetHint(OptimizerHint.NoMrr("t", "i1")));
        Assert.Equal("/*+ NO_MRR(`u` `i1`) */", GetHint(OptimizerHint.NoMrr(users, "i1")));
        Assert.Equal("/*+ NO_ICP(`t` `i1`) */", GetHint(OptimizerHint.NoIcp("t", "i1")));
        Assert.Equal("/*+ NO_ICP(`u` `i1`) */", GetHint(OptimizerHint.NoIcp(users, "i1")));
        Assert.Equal("/*+ NO_RANGE_OPTIMIZATION(`t` `i1`) */", GetHint(OptimizerHint.NoRangeOptimization("t", "i1")));
        Assert.Equal("/*+ NO_RANGE_OPTIMIZATION(`u` `i1`) */", GetHint(OptimizerHint.NoRangeOptimization(users, "i1")));
        Assert.Throws<ArgumentException>(() => OptimizerHint.Index(users, " "));
    }
}
