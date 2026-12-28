using System;
using System.Linq;
using System.Threading.Tasks;
using MySqlConnector;
using Xunit;
using Zenze.Providers.MySql;
using Zenze.Queries.Sessions;
using Zenze.Scaffolding.MySql;
using Zenze.Scaffolding.Schema;

namespace Zenze.IntegrationTests;

/// <summary>
/// Reads a schema from information_schema on a real MySQL server, where the column types, the extras and the key order come from.
/// </summary>
/// <param name="db">The MySQL server shared by the collection</param>
[Collection("mysql")]
public sealed class MySqlSchemaReaderTests(MySqlFixture db)
{
    /// <summary>
    /// Checks that tables, comments, columns with types, nullability, auto-increment, generated columns and ENUM values, composite primary and foreign keys are read; views are not.
    /// </summary>
    [Fact]
    public async Task ReadsTablesColumnsAndKeys()
    {
        await using MySqlDataSource dataSource = new(db.ConnectionString);
        await using QuerySession session = new(dataSource, MySqlDialect.Instance);
        await session.ExecuteAsync("DROP VIEW IF EXISTS schema_view");
        await session.ExecuteAsync("DROP TABLE IF EXISTS schema_line");
        await session.ExecuteAsync("DROP TABLE IF EXISTS schema_order");
        await session.ExecuteAsync("""
            CREATE TABLE schema_order (
                id INT UNSIGNED AUTO_INCREMENT PRIMARY KEY,
                code CHAR(36) NOT NULL COMMENT 'Codice pubblico',
                status ENUM('new','it''s paid','back\\slash') NOT NULL,
                closed TINYINT(1) NOT NULL,
                amount DECIMAL(10,2) NULL,
                doubled DECIMAL(11,2) AS (amount * 2) VIRTUAL,
                created_on DATE NOT NULL,
                created_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP
            ) COMMENT 'Ordini'
            """);
        await session.ExecuteAsync("CREATE TABLE schema_line (order_id INT UNSIGNED NOT NULL, line SMALLINT NOT NULL, note TEXT NULL, PRIMARY KEY (order_id, line), CONSTRAINT fk_schema_line_order FOREIGN KEY (order_id) REFERENCES schema_order (id))");
        await session.ExecuteAsync("CREATE VIEW schema_view AS SELECT id FROM schema_order");

        DatabaseSchema schema = await new MySqlSchemaReader(["schema_order.code"]).GetSchemaAsync(session);

        Assert.DoesNotContain(schema.Tables, table => table.Name == "schema_view");
        TableSchema order = schema.Tables.Single(table => table.Name == "schema_order");
        Assert.Equal("Ordini", order.Comment);
        Assert.Equal(new[] { "id", "code", "status", "closed", "amount", "doubled", "created_on", "created_at" }, order.Columns.Select(column => column.Name).ToArray());
        Assert.Equal(new[] { typeof(uint), typeof(Guid), typeof(string), typeof(bool), typeof(decimal), typeof(decimal), typeof(DateOnly), typeof(DateTime) }, order.Columns.Select(column => column.ClrType).ToArray());
        Assert.Equal(new[] { "id" }, order.PrimaryKey);
        Assert.True(order.Columns[0].IsAutoIncrement);
        Assert.Equal(("Codice pubblico", false), (order.Columns[1].Comment, order.Columns[1].IsNullable));
        Assert.Equal(new[] { "new", "it's paid", "back\\slash" }, order.Columns[2].EnumValues);
        Assert.True(order.Columns[4].IsNullable);
        Assert.Equal((true, false), (order.Columns[5].IsGenerated, order.Columns[7].IsGenerated));

        TableSchema line = schema.Tables.Single(table => table.Name == "schema_line");
        Assert.Null(line.Comment);
        Assert.Equal(new[] { "order_id", "line" }, line.PrimaryKey);
        ForeignKeySchema foreignKey = Assert.Single(line.ForeignKeys);
        Assert.Equal(("fk_schema_line_order", "schema_order"), (foreignKey.Name, foreignKey.ReferencedTable));
        Assert.Equal(new[] { "order_id" }, foreignKey.Columns);
        Assert.Equal(new[] { "id" }, foreignKey.ReferencedColumns);

        await Assert.ThrowsAsync<InvalidOperationException>(() => new MySqlSchemaReader(["schema_order.missing"]).GetSchemaAsync(session));
    }
}
