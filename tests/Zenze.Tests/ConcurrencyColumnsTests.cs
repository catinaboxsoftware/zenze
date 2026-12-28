using System;
using System.Linq;
using Xunit;
using Zenze.Scaffolding.Generation;
using Zenze.Scaffolding.Schema;

namespace Zenze.Tests;

/// <summary>
/// Protects the choice of the concurrency columns: a name alone marks every table, a full name one, and the columns that cannot say whether a row changed are refused.
/// </summary>
public sealed class ConcurrencyColumnsTests
{
    /// <summary>
    /// Holds the key column of the tables of the tests
    /// </summary>
    private static readonly ColumnSchema _id = new("id", "int", typeof(int), false, true, false, null, []);

    /// <summary>
    /// Creates a schema with two tables that have the same columns besides the key
    /// </summary>
    /// <param name="columns">The columns</param>
    /// <returns>The schema</returns>
    private static DatabaseSchema CreateSchema(params ColumnSchema[] columns) => new("shop", [new TableSchema("a", null, [_id, .. columns], ["id"], []), new TableSchema("b", null, [_id, .. columns], ["id"], [], Schema: "other")]);

    /// <summary>
    /// Checks that a name alone marks the column of every table, a name with the table or with the schema only that one, ignoring case.
    /// </summary>
    [Theory]
    [InlineData("version", "ab")]
    [InlineData("A.Version", "a")]
    [InlineData("shop.a.version", "a")]
    [InlineData("other.b.version", "b")]
    public void MarksTheColumnsAskedFor(string column, string tables)
    {
        DatabaseSchema schema = ConcurrencyColumns.Mark(CreateSchema(new ColumnSchema("version", "int", typeof(int), false, false, false, null, [])), [column]);
        Assert.Equal(tables, string.Concat(schema.Tables.Where(table => table.Columns.Any(item => item.IsConcurrencyToken)).Select(table => table.Name)));
    }

    /// <summary>
    /// Checks that a text, a nullable number, a computed column, the key and a missing column are refused; a column the database changes at every update is accepted.
    /// </summary>
    [Fact]
    public void RefusesTheColumnsThatDoNotChangeAtEveryUpdate()
    {
        DatabaseSchema schema = CreateSchema(
            new ColumnSchema("text", "varchar(5)", typeof(string), false, false, false, null, []),
            new ColumnSchema("maybe", "int", typeof(int), true, false, false, null, []),
            new ColumnSchema("computed", "int", typeof(int), false, false, true, null, [], IsUpdatedOnUpdate: true),
            new ColumnSchema("touched", "timestamp", typeof(DateTime), false, false, false, null, [], IsUpdatedOnUpdate: true));
        foreach (string column in new[] { "text", "maybe", "computed", "id", "missing" })
        {
            Assert.Throws<InvalidOperationException>(() => ConcurrencyColumns.Mark(schema, [column]));
        }
        Assert.Contains(ConcurrencyColumns.Mark(schema, ["touched"]).Tables[0].Columns, column => column is { Name: "touched", IsConcurrencyToken: true });
    }

    /// <summary>
    /// Checks that the generator refuses a table with two concurrency columns.
    /// </summary>
    [Fact]
    public void RefusesTwoColumnsInATable()
    {
        ColumnSchema version = new("version", "int", typeof(int), false, false, false, null, [], IsConcurrencyToken: true);
        Assert.Throws<InvalidOperationException>(() => new CodeGenerator(new ScaffoldingOptions("Shop")).CreateFiles(CreateSchema(version, version with { Name = "stamp" })));
    }
}
