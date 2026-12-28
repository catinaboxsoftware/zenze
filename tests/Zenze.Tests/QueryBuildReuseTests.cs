using System.Linq;
using System.Threading.Tasks;
using Xunit;
using Zenze.Providers.MySql;
using Zenze.Queries.Predicates;
using Zenze.Queries.Statements;

namespace Zenze.Tests;

/// <summary>
/// Protects the reuse of the text builder and of the parameter names between builds: a query built after another one, a very long query and builds on many threads
/// write the text they would write on their own, and the parameters past the precomputed names are named as the others.
/// </summary>
public sealed class QueryBuildReuseTests
{
    /// <summary>
    /// Builds a test query with the given number of values in a list condition.
    /// </summary>
    private static SelectQuery CreateQuery(int values)
    {
        PredicateCollection where = new PredicateCollection().AddComparison("id", Enumerable.Range(1, values).ToArray(), Operator.In);
        return new SelectQuery().Select("id").From("t").Where(where);
    }

    /// <summary>
    /// Checks that a short query built after a long one, and the long one again, give the same text as when they are built first, and the parameters keep their names past the 32nd.
    /// </summary>
    [Fact]
    public void QueriesBuiltOneAfterAnotherKeepTheirText()
    {
        (string longSql, var longParameters) = CreateQuery(2000).GetQuery(MySqlDialect.Instance);
        (string shortSql, var shortParameters) = CreateQuery(2).GetQuery(MySqlDialect.Instance);
        Assert.Equal("SELECT `id` FROM `t` WHERE `id` IN (@p0, @p1)", shortSql);
        Assert.Equal(2, shortParameters.Count);
        Assert.Equal(2000, longParameters.Count);
        Assert.StartsWith("SELECT `id` FROM `t` WHERE `id` IN (@p0, @p1, @p2,", longSql);
        Assert.EndsWith("@p31, @p32, @p33, @p34, @p35)", CreateQuery(36).GetQuery(MySqlDialect.Instance).query);
        Assert.Equal(longSql, CreateQuery(2000).GetQuery(MySqlDialect.Instance).query);
    }

    /// <summary>
    /// Checks that queries built at the same time on many threads each give their own text and parameters.
    /// </summary>
    [Fact]
    public void QueriesBuiltOnManyThreadsDoNotMix()
    {
        string[] expected = [.. Enumerable.Range(1, 8).Select(count => CreateQuery(count).GetQuery(MySqlDialect.Instance).query)];
        Parallel.For(0, 400, i =>
        {
            int count = i % 8 + 1;
            (string sql, var parameters) = CreateQuery(count).GetQuery(MySqlDialect.Instance);
            Assert.Equal(expected[count - 1], sql);
            Assert.Equal(count, parameters.Count);
        });
    }
}
