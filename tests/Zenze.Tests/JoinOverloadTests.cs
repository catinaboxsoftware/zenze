using Xunit;
using Zenze.Queries.Clauses;
using Zenze.Queries.Mapping;
using Zenze.Queries.Predicates;
using Zenze.Queries.Statements;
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

    /// <summary>
    /// Checks that the columns of a join are written as given with every overload: with and without a .NET type, of the same type and nullable on one side
    /// </summary>
    [Fact]
    public void JoinOnColumnsAcceptsTypedAndUntypedPairs()
    {
        TestTableMap orders = new("orders", "o", "user_id");
        ColumnMap<int> userId = new(orders, "user_id");
        ColumnMap<int?> parentId = new(orders, "parent_id");
        ColumnMap<int> id = new(new TestTableMap("a", "a", "id"), "id");
        ColumnMap<int?> otherParentId = new(new TestTableMap("a", "a", "id"), "parent_id");
        SelectQuery sub = new SelectQuery().Select("id").From("b");
        (SelectQuery Query, string Keyword, string Condition)[] cases =
        [
            (CreateBaseQuery().InnerJoin(orders, Lower(Column("o.user_id")), orders["user_id"]), "INNER JOIN", "LOWER(\"o\".\"user_id\") = \"o\".\"user_id\""),
            (CreateBaseQuery().InnerJoin(orders, orders["user_id"], Column("a.id")), "INNER JOIN", "\"o\".\"user_id\" = \"a\".\"id\""),
            (CreateBaseQuery().InnerJoin(orders, Column("o.user_id"), Column("a.id")), "INNER JOIN", "\"o\".\"user_id\" = \"a\".\"id\""),
            (CreateBaseQuery().InnerJoin(orders, userId, id), "INNER JOIN", "\"o\".\"user_id\" = \"a\".\"id\""),
            (CreateBaseQuery().InnerJoin(orders, parentId, id), "INNER JOIN", "\"o\".\"parent_id\" = \"a\".\"id\""),
            (CreateBaseQuery().InnerJoin(orders, userId, otherParentId), "INNER JOIN", "\"o\".\"user_id\" = \"a\".\"parent_id\""),
            (CreateBaseQuery().InnerJoin(("orders", "o"), Lower(Column("o.user_id")), orders["user_id"]), "INNER JOIN", "LOWER(\"o\".\"user_id\") = \"o\".\"user_id\""),
            (CreateBaseQuery().InnerJoin(("orders", "o"), orders["user_id"], Column("a.id")), "INNER JOIN", "\"o\".\"user_id\" = \"a\".\"id\""),
            (CreateBaseQuery().InnerJoin(("orders", "o"), Column("o.user_id"), Column("a.id")), "INNER JOIN", "\"o\".\"user_id\" = \"a\".\"id\""),
            (CreateBaseQuery().InnerJoin(("orders", "o"), userId, id), "INNER JOIN", "\"o\".\"user_id\" = \"a\".\"id\""),
            (CreateBaseQuery().InnerJoin(("orders", "o"), parentId, id), "INNER JOIN", "\"o\".\"parent_id\" = \"a\".\"id\""),
            (CreateBaseQuery().InnerJoin(("orders", "o"), userId, otherParentId), "INNER JOIN", "\"o\".\"user_id\" = \"a\".\"parent_id\""),
            (CreateBaseQuery().LeftJoin(orders, Lower(Column("o.user_id")), orders["user_id"]), "LEFT JOIN", "LOWER(\"o\".\"user_id\") = \"o\".\"user_id\""),
            (CreateBaseQuery().LeftJoin(orders, orders["user_id"], Column("a.id")), "LEFT JOIN", "\"o\".\"user_id\" = \"a\".\"id\""),
            (CreateBaseQuery().LeftJoin(orders, Column("o.user_id"), Column("a.id")), "LEFT JOIN", "\"o\".\"user_id\" = \"a\".\"id\""),
            (CreateBaseQuery().LeftJoin(orders, userId, id), "LEFT JOIN", "\"o\".\"user_id\" = \"a\".\"id\""),
            (CreateBaseQuery().LeftJoin(orders, parentId, id), "LEFT JOIN", "\"o\".\"parent_id\" = \"a\".\"id\""),
            (CreateBaseQuery().LeftJoin(orders, userId, otherParentId), "LEFT JOIN", "\"o\".\"user_id\" = \"a\".\"parent_id\""),
            (CreateBaseQuery().LeftJoin(("orders", "o"), Lower(Column("o.user_id")), orders["user_id"]), "LEFT JOIN", "LOWER(\"o\".\"user_id\") = \"o\".\"user_id\""),
            (CreateBaseQuery().LeftJoin(("orders", "o"), orders["user_id"], Column("a.id")), "LEFT JOIN", "\"o\".\"user_id\" = \"a\".\"id\""),
            (CreateBaseQuery().LeftJoin(("orders", "o"), Column("o.user_id"), Column("a.id")), "LEFT JOIN", "\"o\".\"user_id\" = \"a\".\"id\""),
            (CreateBaseQuery().LeftJoin(("orders", "o"), userId, id), "LEFT JOIN", "\"o\".\"user_id\" = \"a\".\"id\""),
            (CreateBaseQuery().LeftJoin(("orders", "o"), parentId, id), "LEFT JOIN", "\"o\".\"parent_id\" = \"a\".\"id\""),
            (CreateBaseQuery().LeftJoin(("orders", "o"), userId, otherParentId), "LEFT JOIN", "\"o\".\"user_id\" = \"a\".\"parent_id\""),
            (CreateBaseQuery().RightJoin(orders, Lower(Column("o.user_id")), orders["user_id"]), "RIGHT JOIN", "LOWER(\"o\".\"user_id\") = \"o\".\"user_id\""),
            (CreateBaseQuery().RightJoin(orders, orders["user_id"], Column("a.id")), "RIGHT JOIN", "\"o\".\"user_id\" = \"a\".\"id\""),
            (CreateBaseQuery().RightJoin(orders, Column("o.user_id"), Column("a.id")), "RIGHT JOIN", "\"o\".\"user_id\" = \"a\".\"id\""),
            (CreateBaseQuery().RightJoin(orders, userId, id), "RIGHT JOIN", "\"o\".\"user_id\" = \"a\".\"id\""),
            (CreateBaseQuery().RightJoin(orders, parentId, id), "RIGHT JOIN", "\"o\".\"parent_id\" = \"a\".\"id\""),
            (CreateBaseQuery().RightJoin(orders, userId, otherParentId), "RIGHT JOIN", "\"o\".\"user_id\" = \"a\".\"parent_id\""),
            (CreateBaseQuery().RightJoin(("orders", "o"), Lower(Column("o.user_id")), orders["user_id"]), "RIGHT JOIN", "LOWER(\"o\".\"user_id\") = \"o\".\"user_id\""),
            (CreateBaseQuery().RightJoin(("orders", "o"), orders["user_id"], Column("a.id")), "RIGHT JOIN", "\"o\".\"user_id\" = \"a\".\"id\""),
            (CreateBaseQuery().RightJoin(("orders", "o"), Column("o.user_id"), Column("a.id")), "RIGHT JOIN", "\"o\".\"user_id\" = \"a\".\"id\""),
            (CreateBaseQuery().RightJoin(("orders", "o"), userId, id), "RIGHT JOIN", "\"o\".\"user_id\" = \"a\".\"id\""),
            (CreateBaseQuery().RightJoin(("orders", "o"), parentId, id), "RIGHT JOIN", "\"o\".\"parent_id\" = \"a\".\"id\""),
            (CreateBaseQuery().RightJoin(("orders", "o"), userId, otherParentId), "RIGHT JOIN", "\"o\".\"user_id\" = \"a\".\"parent_id\""),
            (CreateBaseQuery().FullJoin(orders, Lower(Column("o.user_id")), orders["user_id"]), "FULL JOIN", "LOWER(\"o\".\"user_id\") = \"o\".\"user_id\""),
            (CreateBaseQuery().FullJoin(orders, orders["user_id"], Column("a.id")), "FULL JOIN", "\"o\".\"user_id\" = \"a\".\"id\""),
            (CreateBaseQuery().FullJoin(orders, Column("o.user_id"), Column("a.id")), "FULL JOIN", "\"o\".\"user_id\" = \"a\".\"id\""),
            (CreateBaseQuery().FullJoin(orders, userId, id), "FULL JOIN", "\"o\".\"user_id\" = \"a\".\"id\""),
            (CreateBaseQuery().FullJoin(orders, parentId, id), "FULL JOIN", "\"o\".\"parent_id\" = \"a\".\"id\""),
            (CreateBaseQuery().FullJoin(orders, userId, otherParentId), "FULL JOIN", "\"o\".\"user_id\" = \"a\".\"parent_id\""),
            (CreateBaseQuery().FullJoin(("orders", "o"), Lower(Column("o.user_id")), orders["user_id"]), "FULL JOIN", "LOWER(\"o\".\"user_id\") = \"o\".\"user_id\""),
            (CreateBaseQuery().FullJoin(("orders", "o"), orders["user_id"], Column("a.id")), "FULL JOIN", "\"o\".\"user_id\" = \"a\".\"id\""),
            (CreateBaseQuery().FullJoin(("orders", "o"), Column("o.user_id"), Column("a.id")), "FULL JOIN", "\"o\".\"user_id\" = \"a\".\"id\""),
            (CreateBaseQuery().FullJoin(("orders", "o"), userId, id), "FULL JOIN", "\"o\".\"user_id\" = \"a\".\"id\""),
            (CreateBaseQuery().FullJoin(("orders", "o"), parentId, id), "FULL JOIN", "\"o\".\"parent_id\" = \"a\".\"id\""),
            (CreateBaseQuery().FullJoin(("orders", "o"), userId, otherParentId), "FULL JOIN", "\"o\".\"user_id\" = \"a\".\"parent_id\""),
            (CreateBaseQuery().Join(JoinType.Inner, orders, Lower(Column("o.user_id")), orders["user_id"]), "INNER JOIN", "LOWER(\"o\".\"user_id\") = \"o\".\"user_id\""),
            (CreateBaseQuery().Join(JoinType.Inner, orders, orders["user_id"], Column("a.id")), "INNER JOIN", "\"o\".\"user_id\" = \"a\".\"id\""),
            (CreateBaseQuery().Join(JoinType.Inner, orders, Column("o.user_id"), Column("a.id")), "INNER JOIN", "\"o\".\"user_id\" = \"a\".\"id\""),
            (CreateBaseQuery().Join(JoinType.Inner, orders, userId, id), "INNER JOIN", "\"o\".\"user_id\" = \"a\".\"id\""),
            (CreateBaseQuery().Join(JoinType.Inner, orders, parentId, id), "INNER JOIN", "\"o\".\"parent_id\" = \"a\".\"id\""),
            (CreateBaseQuery().Join(JoinType.Inner, orders, userId, otherParentId), "INNER JOIN", "\"o\".\"user_id\" = \"a\".\"parent_id\""),
            (CreateBaseQuery().Join(JoinType.Inner, ("orders", "o"), Lower(Column("o.user_id")), orders["user_id"]), "INNER JOIN", "LOWER(\"o\".\"user_id\") = \"o\".\"user_id\""),
            (CreateBaseQuery().Join(JoinType.Inner, ("orders", "o"), orders["user_id"], Column("a.id")), "INNER JOIN", "\"o\".\"user_id\" = \"a\".\"id\""),
            (CreateBaseQuery().Join(JoinType.Inner, ("orders", "o"), Column("o.user_id"), Column("a.id")), "INNER JOIN", "\"o\".\"user_id\" = \"a\".\"id\""),
            (CreateBaseQuery().Join(JoinType.Inner, ("orders", "o"), userId, id), "INNER JOIN", "\"o\".\"user_id\" = \"a\".\"id\""),
            (CreateBaseQuery().Join(JoinType.Inner, ("orders", "o"), parentId, id), "INNER JOIN", "\"o\".\"parent_id\" = \"a\".\"id\""),
            (CreateBaseQuery().Join(JoinType.Inner, ("orders", "o"), userId, otherParentId), "INNER JOIN", "\"o\".\"user_id\" = \"a\".\"parent_id\""),
            (CreateBaseQuery().InnerJoin((sub, "o"), Lower(Column("o.user_id")), orders["user_id"]), "INNER JOIN", "LOWER(\"o\".\"user_id\") = \"o\".\"user_id\""),
            (CreateBaseQuery().InnerJoin((sub, "o"), orders["user_id"], Column("a.id")), "INNER JOIN", "\"o\".\"user_id\" = \"a\".\"id\""),
            (CreateBaseQuery().InnerJoin((sub, "o"), Column("o.user_id"), Column("a.id")), "INNER JOIN", "\"o\".\"user_id\" = \"a\".\"id\""),
            (CreateBaseQuery().InnerJoin((sub, "o"), userId, id), "INNER JOIN", "\"o\".\"user_id\" = \"a\".\"id\""),
            (CreateBaseQuery().InnerJoin((sub, "o"), parentId, id), "INNER JOIN", "\"o\".\"parent_id\" = \"a\".\"id\""),
            (CreateBaseQuery().InnerJoin((sub, "o"), userId, otherParentId), "INNER JOIN", "\"o\".\"user_id\" = \"a\".\"parent_id\""),
            (CreateBaseQuery().LeftJoin((sub, "o"), Lower(Column("o.user_id")), orders["user_id"]), "LEFT JOIN", "LOWER(\"o\".\"user_id\") = \"o\".\"user_id\""),
            (CreateBaseQuery().LeftJoin((sub, "o"), orders["user_id"], Column("a.id")), "LEFT JOIN", "\"o\".\"user_id\" = \"a\".\"id\""),
            (CreateBaseQuery().LeftJoin((sub, "o"), Column("o.user_id"), Column("a.id")), "LEFT JOIN", "\"o\".\"user_id\" = \"a\".\"id\""),
            (CreateBaseQuery().LeftJoin((sub, "o"), userId, id), "LEFT JOIN", "\"o\".\"user_id\" = \"a\".\"id\""),
            (CreateBaseQuery().LeftJoin((sub, "o"), parentId, id), "LEFT JOIN", "\"o\".\"parent_id\" = \"a\".\"id\""),
            (CreateBaseQuery().LeftJoin((sub, "o"), userId, otherParentId), "LEFT JOIN", "\"o\".\"user_id\" = \"a\".\"parent_id\""),
            (CreateBaseQuery().RightJoin((sub, "o"), Lower(Column("o.user_id")), orders["user_id"]), "RIGHT JOIN", "LOWER(\"o\".\"user_id\") = \"o\".\"user_id\""),
            (CreateBaseQuery().RightJoin((sub, "o"), orders["user_id"], Column("a.id")), "RIGHT JOIN", "\"o\".\"user_id\" = \"a\".\"id\""),
            (CreateBaseQuery().RightJoin((sub, "o"), Column("o.user_id"), Column("a.id")), "RIGHT JOIN", "\"o\".\"user_id\" = \"a\".\"id\""),
            (CreateBaseQuery().RightJoin((sub, "o"), userId, id), "RIGHT JOIN", "\"o\".\"user_id\" = \"a\".\"id\""),
            (CreateBaseQuery().RightJoin((sub, "o"), parentId, id), "RIGHT JOIN", "\"o\".\"parent_id\" = \"a\".\"id\""),
            (CreateBaseQuery().RightJoin((sub, "o"), userId, otherParentId), "RIGHT JOIN", "\"o\".\"user_id\" = \"a\".\"parent_id\""),
            (CreateBaseQuery().FullJoin((sub, "o"), Lower(Column("o.user_id")), orders["user_id"]), "FULL JOIN", "LOWER(\"o\".\"user_id\") = \"o\".\"user_id\""),
            (CreateBaseQuery().FullJoin((sub, "o"), orders["user_id"], Column("a.id")), "FULL JOIN", "\"o\".\"user_id\" = \"a\".\"id\""),
            (CreateBaseQuery().FullJoin((sub, "o"), Column("o.user_id"), Column("a.id")), "FULL JOIN", "\"o\".\"user_id\" = \"a\".\"id\""),
            (CreateBaseQuery().FullJoin((sub, "o"), userId, id), "FULL JOIN", "\"o\".\"user_id\" = \"a\".\"id\""),
            (CreateBaseQuery().FullJoin((sub, "o"), parentId, id), "FULL JOIN", "\"o\".\"parent_id\" = \"a\".\"id\""),
            (CreateBaseQuery().FullJoin((sub, "o"), userId, otherParentId), "FULL JOIN", "\"o\".\"user_id\" = \"a\".\"parent_id\""),
            (CreateBaseQuery().Join(JoinType.Inner, (sub, "o"), Lower(Column("o.user_id")), orders["user_id"]), "INNER JOIN", "LOWER(\"o\".\"user_id\") = \"o\".\"user_id\""),
            (CreateBaseQuery().Join(JoinType.Inner, (sub, "o"), orders["user_id"], Column("a.id")), "INNER JOIN", "\"o\".\"user_id\" = \"a\".\"id\""),
            (CreateBaseQuery().Join(JoinType.Inner, (sub, "o"), Column("o.user_id"), Column("a.id")), "INNER JOIN", "\"o\".\"user_id\" = \"a\".\"id\""),
            (CreateBaseQuery().Join(JoinType.Inner, (sub, "o"), userId, id), "INNER JOIN", "\"o\".\"user_id\" = \"a\".\"id\""),
            (CreateBaseQuery().Join(JoinType.Inner, (sub, "o"), parentId, id), "INNER JOIN", "\"o\".\"parent_id\" = \"a\".\"id\""),
            (CreateBaseQuery().Join(JoinType.Inner, (sub, "o"), userId, otherParentId), "INNER JOIN", "\"o\".\"user_id\" = \"a\".\"parent_id\"")
        ];
        foreach ((SelectQuery query, string keyword, string condition) in cases)
        {
            string sql = GetAnsiSql(query);
            Assert.StartsWith($"SELECT * FROM \"a\" {keyword} ", sql);
            Assert.EndsWith($" AS \"o\" ON {condition}", sql);
        }
    }
}
