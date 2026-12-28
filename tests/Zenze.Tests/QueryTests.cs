using Xunit;
using Zenze.Queries.Predicates;
using Zenze.Queries.Statements;
using Zenze.TestFixtures;
using static Zenze.Tests.Support.Sql;

namespace Zenze.Tests;

/// <summary>
/// Protects the entry points of <see cref="Query"/>: each one starts the query of its statement, the same as created with <c>new</c>.
/// </summary>
public sealed class QueryTests
{
    /// <summary>
    /// Checks that SELECT, INSERT, UPDATE and DELETE started from <see cref="Query"/> write the same SQL as the queries created with <c>new</c>, with names and with maps.
    /// </summary>
    [Fact]
    public void StartsTheQueryOfEachStatement()
    {
        FixtureTableMap t = new("t");
        PredicateCollection where = new PredicateCollection().AddComparison(t.Id, 1);

        Assert.Equal(GetMySql(new SelectQuery().Select("id").From("users")), GetMySql(Query.Select("id").From("users")));
        Assert.Equal("SELECT `t`.`name` FROM `template` AS `t` WHERE `t`.`id` = @p0", GetMySql(Query.Select(t.Name).From(t).Where(where)));
        Assert.Equal("INSERT INTO `users` (`email`) VALUES (@p0)", GetMySql(Query.InsertInto("users").Values(("email", "a"))));
        Assert.Equal("INSERT INTO `template` (`name`) VALUES (@p0)", GetMySql(Query.InsertInto(t).Value(t.Name, "a")));
        Assert.Equal("UPDATE `template` AS `t` SET `name` = @p0 WHERE `t`.`id` = @p1", GetMySql(Query.Update(t).Set(t.Name, "b").Where(where)));
        Assert.Equal(GetMySql(new UpdateQuery().Update("users", "u").Set("u.name", "b").WithoutWhere()), GetMySql(Query.Update("users", "u").Set("u.name", "b").WithoutWhere()));
        Assert.Equal("DELETE FROM `template` WHERE `template`.`id` = @p0", GetMySql(Query.DeleteFrom(new FixtureTableMap()).Where(new PredicateCollection().AddComparison(new FixtureTableMap().Id, 1))));
        Assert.Equal(GetMySql(new DeleteQuery().From("sessions").WithoutWhere()), GetMySql(Query.DeleteFrom("sessions").WithoutWhere()));
    }
}
