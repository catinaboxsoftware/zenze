using System.Threading.Tasks;
using Xunit;
using Zenze.Providers.MySql;
using Zenze.Providers.PostgreSql;
using Zenze.Queries.Dialects;

namespace Zenze.Tests;

/// <summary>
/// Protects the cache of the wrapped names of a dialect: a name wrapped twice, or once as a pair of table and column, gives the same text as the first time,
/// and the names past the limit of the cache are still wrapped but not kept.
/// </summary>
public sealed class WrappedNameCacheTests
{
    /// <summary>
    /// Checks that a qualified name and a table with a column are wrapped as in the first call, also when repeated, and the second call gives the very text kept by the first.
    /// </summary>
    [Fact]
    public void WrappedNamesAreKeptAndAreTheSameWhenRepeated()
    {
        SqlDialectBase mysql = new MySqlDialect();
        SqlDialectBase postgres = new PostgreSqlDialect();
        Assert.Equal("`t`.`id`", mysql.WrapColumnName("t.id"));
        Assert.Equal("`t`.`id`", mysql.WrapColumnName("t", "id"));
        Assert.Equal("\"t\".\"id\"", postgres.WrapColumnName("t", "id"));
        Assert.Equal("`s`.`t`.*", mysql.WrapColumnName("s.t.*"));
        Assert.Same(mysql.WrapColumnName("t.id"), mysql.WrapColumnName("t.id"));
        Assert.Same(mysql.WrapColumnName("t", "id"), mysql.WrapColumnName("t", "id"));
        Assert.Same(postgres.WrapTableName("shop.orders"), postgres.WrapTableName("shop.orders"));
    }

    /// <summary>
    /// Checks that once the cache is full the names already kept stay kept, and the new ones are wrapped correctly but are not kept.
    /// </summary>
    [Fact]
    public void NamesPastTheLimitAreWrappedButNotKept()
    {
        SqlDialectBase dialect = new MySqlDialect();
        for (int i = 0; i < 5000; i++)
        {
            Assert.Equal($"`t`.`c{i}`", dialect.WrapColumnName("t", $"c{i}"));
        }
        Assert.Same(dialect.WrapColumnName("t", "c0"), dialect.WrapColumnName("t", "c0"));
        string late = dialect.WrapColumnName("t", "c4999");
        Assert.Equal("`t`.`c4999`", late);
        Assert.NotSame(late, dialect.WrapColumnName("t", "c4999"));
    }

    /// <summary>
    /// Names wrapped at the same time on many threads, more than the cache keeps, are all wrapped correctly.
    /// </summary>
    [Fact]
    public void NamesWrappedOnManyThreadsAreCorrect()
    {
        SqlDialectBase dialect = new MySqlDialect();
        Parallel.For(0, 20000, i =>
        {
            Assert.Equal($"`t{i % 50}`.`c{i}`", dialect.WrapColumnName($"t{i % 50}", $"c{i}"));
            Assert.Equal($"`n{i}`", dialect.WrapTableName($"n{i}"));
        });
    }
}
