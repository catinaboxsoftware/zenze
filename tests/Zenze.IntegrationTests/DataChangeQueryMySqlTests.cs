using System.Linq;
using System.Threading.Tasks;
using Xunit;
using Zenze.Queries.Statements;
using static Zenze.Queries.Expressions.SqlExpression;

namespace Zenze.IntegrationTests;

/// <summary>
/// Runs INSERT, UPDATE and DELETE on a real MySQL server, each test on a table of its own, to check that MySQL accepts the generated SQL.
/// </summary>
/// <param name="db">The MySQL server shared by the collection</param>
[Collection("mysql")]
public sealed class DataChangeQueryMySqlTests(MySqlFixture db)
{
    /// <summary>
    /// Checks that the upsert updates the existing row through the row alias, and the ignore keeps it without errors.
    /// </summary>
    [Fact]
    public async Task UpsertAndIgnoreOnDuplicateKeys()
    {
        await db.ExecuteAsync("CREATE TABLE upsert_items (id INT PRIMARY KEY, name VARCHAR(20) NOT NULL, qty INT NOT NULL)");
        await db.GetRowsAsync(new InsertQuery().Into("upsert_items").Values(("id", 1), ("name", "a"), ("qty", 1)).NextRow().Values(("id", 2), ("name", "b"), ("qty", 2)));

        await db.GetRowsAsync(new InsertQuery().Into("upsert_items").Values(("id", 1), ("name", "a2"), ("qty", 10)).NextRow().Values(("id", 3), ("name", "c"), ("qty", 3)).OnConflictUpdate(["id"], "name", "qty"));
        await db.GetRowsAsync(new InsertQuery().Into("upsert_items").Values(("id", 2), ("name", "ignored"), ("qty", 99)).OnConflictIgnore());
        SelectQuery copyQuery = new SelectQuery().Select("s.id", "s.name", "s.qty").From("upsert_items", "s");
        await db.GetRowsAsync(new InsertQuery().Into("upsert_items").Select(copyQuery, "id", "name", "qty").OnConflictIgnore());

        SelectQuery allQuery = new SelectQuery().Select("name", "qty").From("upsert_items").OrderBy("id");
        Assert.Equal(new object?[] { "a2", 10, "b", 2, "c", 3 }, (await db.GetRowsAsync(allQuery)).SelectMany(row => row).ToArray());
    }

    /// <summary>
    /// Checks that single-table UPDATE with ORDER BY and LIMIT changes only the first rows, and single-table DELETE accepts an alias.
    /// </summary>
    [Fact]
    public async Task SingleTableUpdateWithLimitAndDeleteWithAlias()
    {
        await db.ExecuteAsync("""
            CREATE TABLE limit_items (id INT PRIMARY KEY, done BOOL NOT NULL);
            INSERT INTO limit_items VALUES (1, FALSE), (2, FALSE), (3, FALSE);
            """);

        UpdateQuery updateQuery = new UpdateQuery().Update("limit_items").Set("done", true).OrderBy("id").Limit(2);
        updateQuery.GetWhere().AddComparison("done", false);
        await db.GetRowsAsync(updateQuery);

        DeleteQuery deleteQuery = new DeleteQuery().From("limit_items", "l");
        deleteQuery.GetWhere().AddComparison("l.done", false);
        await db.GetRowsAsync(deleteQuery);

        SelectQuery remainingQuery = new SelectQuery().Select("id").From("limit_items").OrderBy("id");
        Assert.Equal(new object?[] { 1, 2 }, (await db.GetRowsAsync(remainingQuery)).SelectMany(row => row).ToArray());
    }

    /// <summary>
    /// Checks that UPDATE with a join copies values from the joined table, and DELETE with a join removes only rows of the first table.
    /// </summary>
    [Fact]
    public async Task UpdateAndDeleteWithJoins()
    {
        await db.ExecuteAsync("""
            CREATE TABLE join_orders (id INT PRIMARY KEY, user_id INT NOT NULL, country CHAR(2) NULL);
            INSERT INTO join_orders VALUES (1, 1, NULL), (2, 2, NULL), (3, 3, NULL);
            """);

        UpdateQuery updateQuery = new UpdateQuery().Update("join_orders", "o").InnerJoin(("users", "u"), "id", "o.user_id").Set("o.country", Column("u.country"));
        updateQuery.GetWhere().AddIsNull("o.country");
        await db.GetRowsAsync(updateQuery);

        DeleteQuery deleteQuery = new DeleteQuery().From("join_orders", "o").InnerJoin(("users", "u"), "id", "o.user_id");
        deleteQuery.GetWhere().AddComparison("u.country", "FR");
        await db.GetRowsAsync(deleteQuery);

        SelectQuery remainingQuery = new SelectQuery().Select("id", "country").From("join_orders").OrderBy("id");
        Assert.Equal(new object?[] { 1, "IT", 2, "IT" }, (await db.GetRowsAsync(remainingQuery)).SelectMany(row => row).ToArray());
        Assert.Equal(3L, await db.GetCountAsync(new SelectQuery().SelectCount().From("users")));
    }
}
