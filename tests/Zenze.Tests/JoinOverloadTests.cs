using Xunit;
using Zenze.Queries;
using Zenze.Queries.Predicates;
using Zenze.Tests.Support;
using static Zenze.Queries.Expressions.SqlExpression;
using static Zenze.Tests.Support.Sql;

namespace Zenze.Tests;

/// <summary>
/// Protects the overloads of the joins: every type of join accepts a mapped table, a table name with its alias and a subquery, and a condition given as a predicate collection,
/// as two columns or as expressions, and each one writes the same SQL.
/// </summary>
public sealed class JoinOverloadTests
{
    /// <summary>
    /// Gets a query on the table a, to which the joins are added
    /// </summary>
    private static SelectQuery CreateBaseQuery() => new SelectQuery().From("a");

    /// <summary>
    /// Checks that every join method writes the keyword of its type and the same condition, for each form of the table and of the condition.
    /// </summary>
    [Fact]
    public void EveryTypeOfJoinAcceptsEveryFormOfTableAndCondition()
    {
        TestTableMap orders = new("orders", "o", "user_id");
        SelectQuery sub = new SelectQuery().Select("id").From("b");
        string[] tables = ["\"orders\" AS \"o\"", "\"orders\" AS \"o\"", "(SELECT \"id\" FROM \"b\") AS \"o\""];
        string[] conditions = ["\"o\".\"user_id\" = \"a\".\"id\"", "\"o\".\"user_id\" = \"a\".\"id\"", "LOWER(\"o\".\"user_id\") = \"a\".\"id\"", "\"o\".\"user_id\" = LOWER(\"a\".\"id\")", "LOWER(\"o\".\"user_id\") = LOWER(\"a\".\"id\")"];
        (string keyword, SelectQuery[] queries)[] cases =
        [
            ("INNER", [
                CreateBaseQuery().InnerJoin(orders, new PredicateCollection().AddRelation("o.user_id", "a.id")),
                CreateBaseQuery().InnerJoin(orders, "user_id", "a.id"),
                CreateBaseQuery().InnerJoin(orders, Lower(Column("o.user_id")), "a.id"),
                CreateBaseQuery().InnerJoin(orders, "user_id", Lower(Column("a.id"))),
                CreateBaseQuery().InnerJoin(orders, Lower(Column("o.user_id")), Lower(Column("a.id"))),
                CreateBaseQuery().InnerJoin(("orders", "o"), new PredicateCollection().AddRelation("o.user_id", "a.id")),
                CreateBaseQuery().InnerJoin(("orders", "o"), "user_id", "a.id"),
                CreateBaseQuery().InnerJoin(("orders", "o"), Lower(Column("o.user_id")), "a.id"),
                CreateBaseQuery().InnerJoin(("orders", "o"), "user_id", Lower(Column("a.id"))),
                CreateBaseQuery().InnerJoin(("orders", "o"), Lower(Column("o.user_id")), Lower(Column("a.id"))),
                CreateBaseQuery().InnerJoin((sub, "o"), new PredicateCollection().AddRelation("o.user_id", "a.id")),
                CreateBaseQuery().InnerJoin((sub, "o"), "user_id", "a.id"),
                CreateBaseQuery().InnerJoin((sub, "o"), Lower(Column("o.user_id")), "a.id"),
                CreateBaseQuery().InnerJoin((sub, "o"), "user_id", Lower(Column("a.id"))),
                CreateBaseQuery().InnerJoin((sub, "o"), Lower(Column("o.user_id")), Lower(Column("a.id")))
            ]),
            ("LEFT", [
                CreateBaseQuery().LeftJoin(orders, new PredicateCollection().AddRelation("o.user_id", "a.id")),
                CreateBaseQuery().LeftJoin(orders, "user_id", "a.id"),
                CreateBaseQuery().LeftJoin(orders, Lower(Column("o.user_id")), "a.id"),
                CreateBaseQuery().LeftJoin(orders, "user_id", Lower(Column("a.id"))),
                CreateBaseQuery().LeftJoin(orders, Lower(Column("o.user_id")), Lower(Column("a.id"))),
                CreateBaseQuery().LeftJoin(("orders", "o"), new PredicateCollection().AddRelation("o.user_id", "a.id")),
                CreateBaseQuery().LeftJoin(("orders", "o"), "user_id", "a.id"),
                CreateBaseQuery().LeftJoin(("orders", "o"), Lower(Column("o.user_id")), "a.id"),
                CreateBaseQuery().LeftJoin(("orders", "o"), "user_id", Lower(Column("a.id"))),
                CreateBaseQuery().LeftJoin(("orders", "o"), Lower(Column("o.user_id")), Lower(Column("a.id"))),
                CreateBaseQuery().LeftJoin((sub, "o"), new PredicateCollection().AddRelation("o.user_id", "a.id")),
                CreateBaseQuery().LeftJoin((sub, "o"), "user_id", "a.id"),
                CreateBaseQuery().LeftJoin((sub, "o"), Lower(Column("o.user_id")), "a.id"),
                CreateBaseQuery().LeftJoin((sub, "o"), "user_id", Lower(Column("a.id"))),
                CreateBaseQuery().LeftJoin((sub, "o"), Lower(Column("o.user_id")), Lower(Column("a.id")))
            ]),
            ("RIGHT", [
                CreateBaseQuery().RightJoin(orders, new PredicateCollection().AddRelation("o.user_id", "a.id")),
                CreateBaseQuery().RightJoin(orders, "user_id", "a.id"),
                CreateBaseQuery().RightJoin(orders, Lower(Column("o.user_id")), "a.id"),
                CreateBaseQuery().RightJoin(orders, "user_id", Lower(Column("a.id"))),
                CreateBaseQuery().RightJoin(orders, Lower(Column("o.user_id")), Lower(Column("a.id"))),
                CreateBaseQuery().RightJoin(("orders", "o"), new PredicateCollection().AddRelation("o.user_id", "a.id")),
                CreateBaseQuery().RightJoin(("orders", "o"), "user_id", "a.id"),
                CreateBaseQuery().RightJoin(("orders", "o"), Lower(Column("o.user_id")), "a.id"),
                CreateBaseQuery().RightJoin(("orders", "o"), "user_id", Lower(Column("a.id"))),
                CreateBaseQuery().RightJoin(("orders", "o"), Lower(Column("o.user_id")), Lower(Column("a.id"))),
                CreateBaseQuery().RightJoin((sub, "o"), new PredicateCollection().AddRelation("o.user_id", "a.id")),
                CreateBaseQuery().RightJoin((sub, "o"), "user_id", "a.id"),
                CreateBaseQuery().RightJoin((sub, "o"), Lower(Column("o.user_id")), "a.id"),
                CreateBaseQuery().RightJoin((sub, "o"), "user_id", Lower(Column("a.id"))),
                CreateBaseQuery().RightJoin((sub, "o"), Lower(Column("o.user_id")), Lower(Column("a.id")))
            ]),
            ("FULL", [
                CreateBaseQuery().FullJoin(orders, new PredicateCollection().AddRelation("o.user_id", "a.id")),
                CreateBaseQuery().FullJoin(orders, "user_id", "a.id"),
                CreateBaseQuery().FullJoin(orders, Lower(Column("o.user_id")), "a.id"),
                CreateBaseQuery().FullJoin(orders, "user_id", Lower(Column("a.id"))),
                CreateBaseQuery().FullJoin(orders, Lower(Column("o.user_id")), Lower(Column("a.id"))),
                CreateBaseQuery().FullJoin(("orders", "o"), new PredicateCollection().AddRelation("o.user_id", "a.id")),
                CreateBaseQuery().FullJoin(("orders", "o"), "user_id", "a.id"),
                CreateBaseQuery().FullJoin(("orders", "o"), Lower(Column("o.user_id")), "a.id"),
                CreateBaseQuery().FullJoin(("orders", "o"), "user_id", Lower(Column("a.id"))),
                CreateBaseQuery().FullJoin(("orders", "o"), Lower(Column("o.user_id")), Lower(Column("a.id"))),
                CreateBaseQuery().FullJoin((sub, "o"), new PredicateCollection().AddRelation("o.user_id", "a.id")),
                CreateBaseQuery().FullJoin((sub, "o"), "user_id", "a.id"),
                CreateBaseQuery().FullJoin((sub, "o"), Lower(Column("o.user_id")), "a.id"),
                CreateBaseQuery().FullJoin((sub, "o"), "user_id", Lower(Column("a.id"))),
                CreateBaseQuery().FullJoin((sub, "o"), Lower(Column("o.user_id")), Lower(Column("a.id")))
            ])
        ];
        foreach ((string keyword, SelectQuery[] queries) in cases)
        {
            for (int i = 0; i < queries.Length; i++)
            {
                Assert.Equal($"SELECT * FROM \"a\" {keyword} JOIN {tables[i / 5]} ON {conditions[i % 5]}", GetAnsiSql(queries[i]));
            }
        }
    }

    /// <summary>
    /// Checks that the join of a given type accepts the same forms of the table and of the condition, and a cross join accepts a mapped table and a subquery.
    /// </summary>
    [Fact]
    public void JoinOfAGivenTypeAcceptsEveryFormAndCrossJoinAcceptsMapsAndSubqueries()
    {
        TestTableMap orders = new("orders", "o", "user_id");
        SelectQuery sub = new SelectQuery().Select("id").From("b");
        Assert.Equal("SELECT * FROM \"a\" LEFT JOIN \"orders\" AS \"o\" ON \"o\".\"user_id\" = \"a\".\"id\" LEFT JOIN \"orders\" AS \"o\" ON LOWER(\"o\".\"user_id\") = \"a\".\"id\" LEFT JOIN \"orders\" AS \"o\" ON \"o\".\"user_id\" = LOWER(\"a\".\"id\")",
            GetAnsiSql(CreateBaseQuery().Join(JoinType.Left, orders, "user_id", "a.id").Join(JoinType.Left, orders, Lower(Column("o.user_id")), "a.id").Join(JoinType.Left, orders, "user_id", Lower(Column("a.id")))));
        Assert.Equal("SELECT * FROM \"a\" INNER JOIN \"orders\" AS \"o\" ON LOWER(\"o\".\"user_id\") = \"a\".\"id\" INNER JOIN \"orders\" AS \"o\" ON \"o\".\"user_id\" = LOWER(\"a\".\"id\")",
            GetAnsiSql(CreateBaseQuery().Join(JoinType.Inner, ("orders", "o"), Lower(Column("o.user_id")), "a.id").Join(JoinType.Inner, ("orders", "o"), "user_id", Lower(Column("a.id")))));
        Assert.Equal("SELECT * FROM \"a\" RIGHT JOIN (SELECT \"id\" FROM \"b\") AS \"o\" ON LOWER(\"o\".\"user_id\") = \"a\".\"id\" RIGHT JOIN (SELECT \"id\" FROM \"b\") AS \"o\" ON \"o\".\"user_id\" = LOWER(\"a\".\"id\") RIGHT JOIN (SELECT \"id\" FROM \"b\") AS \"o\" ON LOWER(\"o\".\"user_id\") = LOWER(\"a\".\"id\")",
            GetAnsiSql(CreateBaseQuery().Join(JoinType.Right, (sub, "o"), Lower(Column("o.user_id")), "a.id").Join(JoinType.Right, (sub, "o"), "user_id", Lower(Column("a.id"))).Join(JoinType.Right, (sub, "o"), Lower(Column("o.user_id")), Lower(Column("a.id")))));
        Assert.Equal("SELECT * FROM \"a\" CROSS JOIN \"orders\" AS \"o\" CROSS JOIN (SELECT \"id\" FROM \"b\") AS \"s\"", GetAnsiSql(CreateBaseQuery().CrossJoin(orders).CrossJoin((sub, "s"))));
    }
}
