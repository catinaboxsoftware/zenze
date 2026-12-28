using System.Text.RegularExpressions;
using Xunit;
using Zenze.Providers.MariaDb;
using Zenze.Providers.MySql;
using Zenze.Providers.PostgreSql;
using Zenze.Queries.Expressions;
using Zenze.Queries.Predicates;
using Zenze.Queries.Statements;

namespace Zenze.Tests;

/// <summary>
/// Protects the indented form of GetQuery: one clause per line, subqueries indented, strings, quoted identifiers, comments and function arguments left as they are,
/// and the same text as the compact form apart from the white space.
/// </summary>
public sealed class QueryFormatTests
{
    /// <summary>
    /// Checks that a SELECT with a tag, joins, a subquery, a window function and paging is written one clause per line, the subquery indented.
    /// </summary>
    [Fact]
    public void IndentsTheClausesAndTheSubqueries()
    {
        SelectQuery paidQuery = new SelectQuery().Select("p.order_id").From("payments", "p");
        SelectQuery query = new SelectQuery().AddTag("Orders.List").Select("o.id").Select(SqlExpression.Sum("o.total").Over(SqlWindow.PartitionBy("o.user_id").OrderBy("o.id")).As("running"))
            .From("orders", "o").InnerJoin(("users", "u"), "id", "o.user_id").Where(w => w.AddComparison("o.id", paidQuery, Operator.In)).OrderBy("o.id").Limit(20).Offset(40);
        const string EXPECTED = "/* Orders.List */\n"
            + "SELECT `o`.`id`, SUM(`o`.`total`) OVER (PARTITION BY `o`.`user_id` ORDER BY `o`.`id` ASC) AS `running`\n"
            + "FROM `orders` AS `o`\n"
            + "INNER JOIN `users` AS `u` ON `u`.`id` = `o`.`user_id`\n"
            + "WHERE `o`.`id` IN (\n"
            + "    SELECT `p`.`order_id`\n"
            + "    FROM `payments` AS `p`\n"
            + ")\n"
            + "ORDER BY `o`.`id` ASC\n"
            + "LIMIT 20 OFFSET 40";
        Assert.Equal(EXPECTED, query.GetQuery(MySqlDialect.Instance, QueryFormat.Indented).query);
        Assert.Equal(RemoveSpaces(query.GetQuery(MySqlDialect.Instance).query), RemoveSpaces(EXPECTED));
    }

    /// <summary>
    /// Checks that DELETE keeps its FROM, the MariaDB VALUES() function stays in its clause, DO UPDATE keeps its SET, the combined query of a UNION is indented.
    /// </summary>
    [Fact]
    public void KeepsTheKeywordsThatBelongToTheirClause()
    {
        Assert.Equal("/* cleanup */\nDELETE FROM `sessions`\nWHERE `active` = @p0", new DeleteQuery().AddTag("cleanup").From("sessions").Where(w => w.AddComparison("active", false)).GetQuery(MySqlDialect.Instance, QueryFormat.Indented).query);
        Assert.Equal("INSERT INTO `users` (`id`, `email`)\nVALUES (@p0, @p1)\nON DUPLICATE KEY UPDATE `email` = VALUES(`email`)", new InsertQuery().Into("users").Values(("id", 1), ("email", "a")).OnConflictUpdate(["id"], "email").GetQuery(MariaDbDialect.Instance, QueryFormat.Indented).query);
        Assert.Equal("INSERT INTO \"users\" (\"id\", \"email\")\nVALUES (@p0, @p1)\nON CONFLICT (\"id\") DO UPDATE SET \"email\" = EXCLUDED.\"email\"\nRETURNING \"id\"", new InsertQuery().Into("users").Values(("id", 1), ("email", "a")).OnConflictUpdate(["id"], "email").Returning("id").GetQuery(PostgreSqlDialect.Instance, QueryFormat.Indented).query);
        Assert.Equal("SELECT \"id\"\nFROM \"a\"\nUNION ALL (\n    SELECT \"id\"\n    FROM \"b\"\n)", new SelectQuery().Select("id").From("a").UnionAll(new SelectQuery().Select("id").From("b")).GetQuery(PostgreSqlDialect.Instance, QueryFormat.Indented).query);
    }

    /// <summary>
    /// Checks that a subquery with its tag is indented with the tag on its own line, and the CTE of the query of an INSERT starts its line.
    /// </summary>
    [Fact]
    public void IndentsTaggedSubqueriesAndCtesOfInserts()
    {
        SelectQuery paidQuery = new SelectQuery().AddTag("inner").Select("p.order_id").From("payments", "p");
        Assert.Equal("SELECT *\nFROM `orders`\nWHERE `id` IN (\n    /* inner */\n    SELECT `p`.`order_id`\n    FROM `payments` AS `p`\n)", new SelectQuery().From("orders").Where(w => w.AddComparison("id", paidQuery, Operator.In)).GetQuery(MySqlDialect.Instance, QueryFormat.Indented).query);
        SelectQuery sourceQuery = new SelectQuery().With("c", new SelectQuery().Select("id").From("orders")).Select("id").From("c");
        Assert.Equal("INSERT INTO \"t\" (\"order_id\")\nWITH \"c\" AS (\n    SELECT \"id\"\n    FROM \"orders\"\n)\nSELECT \"id\"\nFROM \"c\"", new InsertQuery().Into("t").Select(sourceQuery, "order_id").GetQuery(PostgreSqlDialect.Instance, QueryFormat.Indented).query);
    }

    /// <summary>
    /// Checks that the keywords inside strings, also after a backslash escape on MySQL in single or double quotes, inside quoted identifiers and after IS DISTINCT do not start a line.
    /// </summary>
    [Fact]
    public void LeavesStringsAndIdentifiersAsTheyAre()
    {
        Assert.Equal("SELECT 'it\\' s FROM x' AS `a WHERE b`\nFROM `t`", new SelectQuery().SelectRaw("'it\\' s FROM x' AS `a WHERE b`").From("t").GetQuery(MySqlDialect.Instance, QueryFormat.Indented).query);
        Assert.Equal("SELECT 'a '' FROM b' AS \"x\"\nFROM \"t\"", new SelectQuery().SelectRaw("'a '' FROM b' AS \"x\"").From("t").GetQuery(PostgreSqlDialect.Instance, QueryFormat.Indented).query);
        Assert.Equal("SELECT \"a\\\" FROM b\" AS x\nFROM `t`", new SelectQuery().SelectRaw("\"a\\\" FROM b\" AS x").From("t").GetQuery(MySqlDialect.Instance, QueryFormat.Indented).query);
        Assert.Equal("SELECT *\nFROM \"t\"\nWHERE a IS DISTINCT FROM b", new SelectQuery().From("t").Where(w => w.AddRaw("a IS DISTINCT FROM b")).GetQuery(PostgreSqlDialect.Instance, QueryFormat.Indented).query);
    }

    /// <summary>
    /// Removes the white space of a text, to compare the indented form with the compact one
    /// </summary>
    /// <param name="sql">The SQL text</param>
    /// <returns>The text without white space</returns>
    private static string RemoveSpaces(string sql) => Regex.Replace(sql, @"\s+", "");
}
